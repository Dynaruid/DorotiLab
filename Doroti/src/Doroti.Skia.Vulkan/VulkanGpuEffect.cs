using Doroti.Skia.Rendering;
using Silk.NET.Vulkan;
using SkiaSharp;
using VkImage = Silk.NET.Vulkan.Image;

namespace Doroti.Skia.Vulkan;

// All resources belong to the existing host device and queue. This executor
// deliberately owns its input allocation; Skia saveLayer textures are private.
internal sealed unsafe class VulkanGpuEffect(
    Vk vk, PhysicalDevice physical, Device device, Queue queue, uint family,
    VulkanObserver observer, SkiaGraphiteSession session) : ISkiaGpuEffectBackend, IDisposable
{
    private Fence _cancellationFence;
    private readonly Dictionary<string, CachedPipeline> _pipelines = [];
    internal long PipelineCreations { get; private set; }
    internal long PipelineHits { get; private set; }
    public void Draw(SKCanvas destination, int width, int height, Action<SKCanvas> capture,
        Doroti.Ui.GpuEffectProgram program, Doroti.Ui.GpuEffectParameters parameters, float logicalWidth = 0, float logicalHeight = 0)
    {
        var variant = program.GetVariant("vulkan-fragment");
        if (parameters.Bytes.Length != program.ParameterByteCount)
            throw new ArgumentException($"Effect '{program.AssetId}' requires {program.ParameterByteCount} uniform bytes, received {parameters.Bytes.Length}.");
        Draw(destination, width, height, capture, variant.Vertex, variant.Fragment, variant.EntryPoint, parameters.Bytes, parameters.Time, parameters.DeltaTime, logicalWidth, logicalHeight,
            program.InputFilter == Doroti.Ui.GpuEffectInputFilter.Linear, program.ResolveInputMipLevels(width, height));
    }
    internal long Draws { get; private set; }
    /// <summary>Allocated effect memory: textures in use, pooled textures and uniform buffers.</summary>
    internal long LiveBytes => Interlocked.Read(ref _liveBytes);
    internal long PeakBytes { get; private set; }
    internal long TextureAllocations { get; private set; }
    internal long TextureReuses { get; private set; }
    internal long CancellationFences { get; private set; }
    // The budget bounds the targets one frame's effects may hold. Targets of earlier frames stay
    // allocated until their GPU work completes; counting them here would make admission depend on
    // GPU timing, so they only count against the larger live limit.
    private const long Budget = 256L * 1024 * 1024, LiveLimit = 3 * Budget;
    private SkiaGraphiteSession.Frame? _budgetFrame;
    private long _frameBytes;
    private long _liveBytes;
    // Pooled textures are spare: they never reduce what a frame may use.
    private long Remaining => Math.Max(0, Math.Min(LiveLimit - (LiveBytes - Interlocked.Read(ref _pooledBytes)),
        Budget - (_budgetFrame is not null && ReferenceEquals(session.ActiveFrame, _budgetFrame) ? _frameBytes : 0)));
    public long AvailableCaptureBytes => Remaining;

    private void ChargeFrame(long size)
    {
        var frame = session.ActiveFrame;
        if (!ReferenceEquals(frame, _budgetFrame)) { _budgetFrame = frame; _frameBytes = 0; }
        _frameBytes += size;
    }

    private void AddLive(long size) => PeakBytes = Math.Max(PeakBytes, Interlocked.Add(ref _liveBytes, size));

    // Allocating two or three full-size targets for every effect of every frame cost more CPU
    // time than the passes themselves. A frame's targets return here once its GPU work has
    // completed and the next frame of the same size takes them back. Nothing enters the owner
    // thread after the last frame, so a timer frees what stayed unused: destroying an image no
    // command buffer refers to needs no other synchronisation than this gate.
    private const long PoolIdleMilliseconds = 750;
    private const int PoolTimerMilliseconds = 250;
    private readonly object _poolGate = new();
    private readonly List<Texture> _pool = [];
    private sealed record UniformBuffer(Silk.NET.Vulkan.Buffer Buffer, DeviceMemory Memory, int Size, long Bytes)
    {
        public long ReturnedAt;
    }

    private readonly List<UniformBuffer> _uniforms = [];
    private long _pooledBytes;
    private Timer? _poolTimer;
    private bool _poolTimerArmed, _disposed;

    private sealed class Texture(VkImage image, DeviceMemory memory, long bytes, ImageCreateInfo create)
    {
        internal readonly VkImage Image = image;
        internal readonly DeviceMemory Memory = memory;
        internal readonly long Bytes = bytes;
        internal readonly ImageCreateInfo Create = create;
        internal long ReturnedAt;
        internal bool Tracked => Create.MipLevels == 1;
        internal bool Matches(int width, int height, int mipLevels) =>
            Create.Extent.Width == (uint)width && Create.Extent.Height == (uint)height && Create.MipLevels == (uint)mipLevels;
    }

    private VkImage Rent(int width, int height, Resources resources, int mipLevels = 1)
    {
        Texture? texture = null;
        lock (_poolGate)
            for (var i = _pool.Count - 1; i >= 0; i--) // newest first, so a surplus ages out
                if (_pool[i].Matches(width, height, mipLevels))
                {
                    texture = _pool[i];
                    _pool.RemoveAt(i);
                    Interlocked.Add(ref _pooledBytes, -texture.Bytes);
                    break;
                }
        if (texture is null) { texture = Allocate(width, height, mipLevels); TextureAllocations++; }
        else TextureReuses++;
        resources.Textures.Add(texture);
        ChargeFrame(texture.Bytes);
        // A mipmapped image is never wrapped by Skia; its layouts are local to one command buffer.
        // A reused target is registered again as undefined: each pass rewrites all of it.
        if (texture.Tracked) observer.RegisterHostTarget(texture.Image.Handle, texture.Create);
        return texture.Image;
    }

    private void Return(List<Texture> textures, List<UniformBuffer> uniforms)
    {
        var now = Environment.TickCount64;
        lock (_poolGate)
        {
            foreach (var texture in textures)
            {
                if (texture.Tracked) observer.ForgetHostTarget(texture.Image.Handle);
                texture.ReturnedAt = now;
                _pool.Add(texture);
                Interlocked.Add(ref _pooledBytes, texture.Bytes);
            }
            textures.Clear();
            foreach (var buffer in uniforms)
            {
                buffer.ReturnedAt = now;
                _uniforms.Add(buffer);
                Interlocked.Add(ref _pooledBytes, buffer.Bytes);
            }
            uniforms.Clear();
            if (_disposed) { Trim(long.MaxValue, 0); return; }
            Trim(now, Budget); // sizes left behind by a resize
            if (_pool.Count == 0 && _uniforms.Count == 0 || _poolTimerArmed) return;
            _poolTimer ??= new Timer(_ => Expire());
            _poolTimer.Change(PoolTimerMilliseconds, Timeout.Infinite);
            _poolTimerArmed = true;
        }
    }

    private void Expire()
    {
        lock (_poolGate)
        {
            _poolTimerArmed = false;
            if (_disposed) return;
            Trim(Environment.TickCount64, Budget);
            if (_pool.Count == 0 && _uniforms.Count == 0) return;
            _poolTimer!.Change(PoolTimerMilliseconds, Timeout.Infinite);
            _poolTimerArmed = true;
        }
    }

    // Under the gate. Frees textures idle since before `now - PoolIdleMilliseconds`, then the
    // oldest ones until at most `keepBytes` stay pooled.
    private void Trim(long now, long keepBytes)
    {
        while (_uniforms.Count != 0 && (now - _uniforms[0].ReturnedAt >= PoolIdleMilliseconds || _pooledBytes > keepBytes))
        {
            var buffer = _uniforms[0];
            _uniforms.RemoveAt(0);
            Interlocked.Add(ref _pooledBytes, -buffer.Bytes);
            vk.DestroyBuffer(device, buffer.Buffer, null);
            vk.FreeMemory(device, buffer.Memory, null);
            Interlocked.Add(ref _liveBytes, -buffer.Bytes);
        }
        while (_pool.Count != 0 && (now - _pool[0].ReturnedAt >= PoolIdleMilliseconds || _pooledBytes > keepBytes))
        {
            var texture = _pool[0];
            _pool.RemoveAt(0);
            Interlocked.Add(ref _pooledBytes, -texture.Bytes);
            vk.DestroyImage(device, texture.Image, null);
            vk.FreeMemory(device, texture.Memory, null);
            Interlocked.Add(ref _liveBytes, -texture.Bytes);
        }
    }

    internal void Draw(SKCanvas destination, int width, int height, Action<SKCanvas> capture,
        ReadOnlySpan<byte> vertex, ReadOnlySpan<byte> fragment, string entryPoint = "main",
        ReadOnlySpan<byte> parameters = default, float time = 0, float deltaTime = 0, float logicalWidth = 0, float logicalHeight = 0,
        bool linear = false, int mipLevels = 1)
    {
        // A mipmapped input is a second, executor-private image: capture targets stay
        // single-level because Skia and the observer track one layout per host target.
        var texels = checked((long)width * height * 4);
        if (width < 1 || height < 1 || mipLevels < 1 ||
            texels * 2 + (mipLevels > 1 ? texels + (texels + 2) / 3 : 0) > Remaining)
            throw new NotSupportedException("GPU effect exceeds the texture memory budget.");
        var frame = session.RecordingFrame;
        var resources = new Resources(this);
        frame.RetainUntilGpuCompletion(resources);
        resources.Input = Rent(width, height, resources);
        resources.Output = Rent(width, height, resources);
        if (mipLevels > 1) resources.Mips = Rent(width, height, resources, mipLevels);
        resources.MipLevels = mipLevels;
        resources.InputTarget = session.CreateVulkanTarget(width, height, TextureInfo,
            (int)ImageLayout.Undefined, family, (nint)resources.Input.Handle, SKColorType.Rgba8888);
        capture(resources.InputTarget.Canvas);
        CreatePipeline(resources, width, height, vertex, fragment, entryPoint, parameters, time, deltaTime, logicalWidth, logicalHeight, linear);
        frame.SubmitSegment(CompleteCancelledSegments);
        var inputState = resources.InputTarget.GetState();
        RecordAndSubmit(resources, width, height, (ImageLayout)inputState.Layout);
        resources.OutputImage = session.WrapVulkanImage(width, height, TextureInfo,
            (int)ImageLayout.ShaderReadOnlyOptimal, family, (nint)resources.Output.Handle);
        destination.DrawImage(resources.OutputImage.Image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        Draws++;
    }


    private static readonly ImageUsageFlags Usage = ImageUsageFlags.ColorAttachmentBit |
        ImageUsageFlags.InputAttachmentBit | ImageUsageFlags.SampledBit |
        ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit;
    private static SKGraphiteVkTextureInfo TextureInfo => new()
    {
        SampleCount = 1, Format = (int)Format.R8G8B8A8Unorm,
        ImageTiling = (int)ImageTiling.Optimal, ImageUsageFlags = (uint)Usage,
        AspectMask = (uint)ImageAspectFlags.ColorBit,
    };

    private Texture Allocate(int width, int height, int mipLevels)
    {
        var create = new ImageCreateInfo
        {
            SType = StructureType.ImageCreateInfo, ImageType = ImageType.Type2D,
            Format = Format.R8G8B8A8Unorm, Extent = new((uint)width, (uint)height, 1),
            MipLevels = (uint)mipLevels, ArrayLayers = 1, Samples = SampleCountFlags.Count1Bit,
            Tiling = ImageTiling.Optimal, Usage = Usage, SharingMode = SharingMode.Exclusive,
        };
        Check(vk.CreateImage(device, &create, null, out var image));
        DeviceMemory memory = default;
        try
        {
            vk.GetImageMemoryRequirements(device, image, out var requirements);
            if (requirements.Size > (ulong)Remaining)
                throw new NotSupportedException("GPU effect allocation exceeds memory budget.");
            vk.GetPhysicalDeviceMemoryProperties(physical, out var properties);
            uint type = uint.MaxValue;
            for (uint i = 0; i < properties.MemoryTypeCount; i++)
                if ((requirements.MemoryTypeBits & (1u << (int)i)) != 0 &&
                    (properties.MemoryTypes[(int)i].PropertyFlags & MemoryPropertyFlags.DeviceLocalBit) != 0)
                { type = i; break; }
            if (type == uint.MaxValue) throw new NotSupportedException("No device-local effect memory.");
            // Spare textures of another size give way before the allocation would pass the limit.
            if (LiveBytes + (long)requirements.Size > LiveLimit)
                lock (_poolGate) Trim(long.MaxValue, 0);
            var allocate = new MemoryAllocateInfo
            {
                SType = StructureType.MemoryAllocateInfo, AllocationSize = requirements.Size,
                MemoryTypeIndex = type,
            };
            Check(vk.AllocateMemory(device, &allocate, null, out memory));
            Check(vk.BindImageMemory(device, image, memory, 0));
            AddLive((long)requirements.Size);
            return new Texture(image, memory, (long)requirements.Size, create);
        }
        catch
        {
            vk.DestroyImage(device, image, null);
            if (memory.Handle != 0) vk.FreeMemory(device, memory, null);
            throw;
        }
    }

    private ImageView View(VkImage image, Resources r, int mipLevels = 1)
    {
        var info = new ImageViewCreateInfo
        {
            SType = StructureType.ImageViewCreateInfo, Image = image,
            ViewType = ImageViewType.Type2D, Format = Format.R8G8B8A8Unorm,
            SubresourceRange = new(ImageAspectFlags.ColorBit, 0, (uint)mipLevels, 0, 1),
        };
        Check(vk.CreateImageView(device, &info, null, out var view));
        r.Views.Add(view);
        return view;
    }

    private ShaderModule Shader(ReadOnlySpan<byte> bytes, Resources r)
    {
        if (bytes.Length < 20 || bytes.Length % 4 != 0 ||
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes) != 0x07230203)
            throw new InvalidDataException("Invalid SPIR-V effect module.");
        fixed (byte* code = bytes)
        {
            var info = new ShaderModuleCreateInfo
            { SType = StructureType.ShaderModuleCreateInfo, CodeSize = (nuint)bytes.Length, PCode = (uint*)code };
            Check(vk.CreateShaderModule(device, &info, null, out var shader));
            r.Shaders.Add(shader);
            return shader;
        }
    }

    // All programs use the same binding ABI and RGBA8 attachment on this device.
    private DescriptorSetLayout _setLayout, _parameterLayout;
    private PipelineLayout _pipelineLayout;
    private RenderPass _pass;
    private readonly Dictionary<(bool Linear, int Levels), Sampler> _samplers = [];

    private void ReleaseLayouts()
    {
        if (_pass.Handle != 0) vk.DestroyRenderPass(device, _pass, null);
        if (_pipelineLayout.Handle != 0) vk.DestroyPipelineLayout(device, _pipelineLayout, null);
        if (_setLayout.Handle != 0) vk.DestroyDescriptorSetLayout(device, _setLayout, null);
        if (_parameterLayout.Handle != 0) vk.DestroyDescriptorSetLayout(device, _parameterLayout, null);
        _pass = default;
        _pipelineLayout = default;
        _setLayout = _parameterLayout = default;
    }

    private void EnsureLayouts()
    {
        if (_pass.Handle != 0) return;
        try
        {
            DescriptorSetLayoutBinding* bindings = stackalloc DescriptorSetLayoutBinding[3];
            bindings[0] = new() { Binding = 0, DescriptorCount = 1, DescriptorType = DescriptorType.SampledImage, StageFlags = ShaderStageFlags.FragmentBit };
            bindings[1] = new() { Binding = 1, DescriptorCount = 1, DescriptorType = DescriptorType.Sampler, StageFlags = ShaderStageFlags.FragmentBit };
            bindings[2] = new() { Binding = 2, DescriptorCount = 1, DescriptorType = DescriptorType.UniformBuffer, StageFlags = ShaderStageFlags.FragmentBit };
            var layout = new DescriptorSetLayoutCreateInfo
            { SType = StructureType.DescriptorSetLayoutCreateInfo, BindingCount = 3, PBindings = bindings };
            Check(vk.CreateDescriptorSetLayout(device, &layout, null, out _setLayout));
            var parameterBinding = new DescriptorSetLayoutBinding(0, DescriptorType.UniformBuffer, 1, ShaderStageFlags.FragmentBit);
            var parameterLayout = new DescriptorSetLayoutCreateInfo
            { SType = StructureType.DescriptorSetLayoutCreateInfo, BindingCount = 1, PBindings = &parameterBinding };
            Check(vk.CreateDescriptorSetLayout(device, &parameterLayout, null, out _parameterLayout));
            DescriptorSetLayout* setLayouts = stackalloc DescriptorSetLayout[2] { _setLayout, _parameterLayout };
            var pipelineLayout = new PipelineLayoutCreateInfo
            { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 2, PSetLayouts = setLayouts };
            Check(vk.CreatePipelineLayout(device, &pipelineLayout, null, out _pipelineLayout));
            var attachment = new AttachmentDescription
            {
                Format = Format.R8G8B8A8Unorm, Samples = SampleCountFlags.Count1Bit,
                LoadOp = AttachmentLoadOp.DontCare, StoreOp = AttachmentStoreOp.Store,
                StencilLoadOp = AttachmentLoadOp.DontCare, StencilStoreOp = AttachmentStoreOp.DontCare,
                InitialLayout = ImageLayout.ColorAttachmentOptimal, FinalLayout = ImageLayout.ColorAttachmentOptimal,
            };
            var reference = new AttachmentReference(0, ImageLayout.ColorAttachmentOptimal);
            var subpass = new SubpassDescription
            { PipelineBindPoint = PipelineBindPoint.Graphics, ColorAttachmentCount = 1, PColorAttachments = &reference };
            var renderPass = new RenderPassCreateInfo
            { SType = StructureType.RenderPassCreateInfo, AttachmentCount = 1, PAttachments = &attachment, SubpassCount = 1, PSubpasses = &subpass };
            Check(vk.CreateRenderPass(device, &renderPass, null, out _pass));
        }
        catch
        {
            ReleaseLayouts();
            throw;
        }
    }

    private void CreatePipeline(Resources r, int width, int height,
        ReadOnlySpan<byte> vertex, ReadOnlySpan<byte> fragment, string entryPoint, ReadOnlySpan<byte> parameters, float time, float deltaTime, float logicalWidth, float logicalHeight, bool linear)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        hash.AppendData(vertex); hash.AppendData(fragment);
        var pipelineKey = Convert.ToHexStringLower(hash.GetHashAndReset()) + $"/{entryPoint}";
        var inputView = r.MipLevels > 1 ? View(r.Mips, r, r.MipLevels) : View(r.Input, r);
        var outputView = View(r.Output, r);
        var samplerKey = (linear, r.MipLevels);
        if (!_samplers.TryGetValue(samplerKey, out var inputSampler))
        {
            var filter = linear ? Filter.Linear : Filter.Nearest;
            var samplerInfo = new SamplerCreateInfo
            {
                SType = StructureType.SamplerCreateInfo, MagFilter = filter, MinFilter = filter,
                MipmapMode = r.MipLevels > 1 ? SamplerMipmapMode.Linear : SamplerMipmapMode.Nearest,
                AddressModeU = SamplerAddressMode.ClampToEdge, AddressModeV = SamplerAddressMode.ClampToEdge,
                AddressModeW = SamplerAddressMode.ClampToEdge, MaxLod = r.MipLevels - 1,
            };
            Check(vk.CreateSampler(device, &samplerInfo, null, out inputSampler));
            _samplers.Add(samplerKey, inputSampler);
        }
        EnsureLayouts();
        DescriptorSetLayout* setLayouts = stackalloc DescriptorSetLayout[2] { _setLayout, _parameterLayout };
        DescriptorPoolSize* sizes = stackalloc DescriptorPoolSize[3];
        sizes[0] = new(DescriptorType.SampledImage, 1);
        sizes[1] = new(DescriptorType.Sampler, 1);
        sizes[2] = new(DescriptorType.UniformBuffer, 2);
        var pool = new DescriptorPoolCreateInfo
        { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 2, PoolSizeCount = 3, PPoolSizes = sizes };
        Check(vk.CreateDescriptorPool(device, &pool, null, out r.DescriptorPool));
        var allocate = new DescriptorSetAllocateInfo
        { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = r.DescriptorPool, DescriptorSetCount = 2, PSetLayouts = setLayouts };
        DescriptorSet* sets = stackalloc DescriptorSet[2];
        Check(vk.AllocateDescriptorSets(device, &allocate, sets));
        r.Set = sets[0];
        r.ParameterSet = sets[1];
        var inputInfo = new DescriptorImageInfo(default, inputView, ImageLayout.ShaderReadOnlyOptimal);
        var sampler = new DescriptorImageInfo(inputSampler, default, ImageLayout.Undefined);
        Span<byte> frameBytes = stackalloc byte[32];
        frameBytes.Clear();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(frameBytes, (uint)width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(frameBytes[4..], (uint)height);
        frameBytes[..8].CopyTo(frameBytes[8..]);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(frameBytes[16..], logicalWidth > 0 ? logicalWidth : width);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(frameBytes[20..], logicalHeight > 0 ? logicalHeight : height);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(frameBytes[24..], time);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(frameBytes[28..], deltaTime);
        var frameBuffer = Uniform(r, frameBytes);
        var userBuffer = Uniform(r, parameters);
        WriteDescriptorSet* writes = stackalloc WriteDescriptorSet[4];
        writes[0] = new() { SType = StructureType.WriteDescriptorSet, DstSet = r.Set, DstBinding = 0, DescriptorCount = 1, DescriptorType = DescriptorType.SampledImage, PImageInfo = &inputInfo };
        writes[1] = new() { SType = StructureType.WriteDescriptorSet, DstSet = r.Set, DstBinding = 1, DescriptorCount = 1, DescriptorType = DescriptorType.Sampler, PImageInfo = &sampler };
        writes[2] = new() { SType = StructureType.WriteDescriptorSet, DstSet = r.Set, DstBinding = 2, DescriptorCount = 1, DescriptorType = DescriptorType.UniformBuffer, PBufferInfo = &frameBuffer };
        writes[3] = new() { SType = StructureType.WriteDescriptorSet, DstSet = r.ParameterSet, DstBinding = 0, DescriptorCount = 1, DescriptorType = DescriptorType.UniformBuffer, PBufferInfo = &userBuffer };
        vk.UpdateDescriptorSets(device, 4, writes, 0, null);

        var framebuffer = new FramebufferCreateInfo
        { SType = StructureType.FramebufferCreateInfo, RenderPass = _pass, AttachmentCount = 1, PAttachments = &outputView, Width = (uint)width, Height = (uint)height, Layers = 1 };
        Check(vk.CreateFramebuffer(device, &framebuffer, null, out r.Framebuffer));
        if (_pipelines.TryGetValue(pipelineKey, out var cached))
        {
            r.CachedPipeline = cached.Retain();
            r.Pipeline = cached.Pipeline;
            PipelineHits++;
        }
        else
        {
        var vs = Shader(vertex, r);
        var fs = Shader(fragment, r);
        var entry = System.Text.Encoding.UTF8.GetBytes(entryPoint + "\0");
        var vertexEntry = "main\0"u8;
        fixed (byte* name = entry)
        fixed (byte* vertexName = vertexEntry)
        {
            PipelineShaderStageCreateInfo* stages = stackalloc PipelineShaderStageCreateInfo[2];
            stages[0] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.VertexBit, Module = vs, PName = vertexName };
            stages[1] = new() { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.FragmentBit, Module = fs, PName = name };
            var vertexInput = new PipelineVertexInputStateCreateInfo { SType = StructureType.PipelineVertexInputStateCreateInfo };
            var assembly = new PipelineInputAssemblyStateCreateInfo { SType = StructureType.PipelineInputAssemblyStateCreateInfo, Topology = PrimitiveTopology.TriangleList };
            DynamicState* states = stackalloc DynamicState[2] { DynamicState.Viewport, DynamicState.Scissor };
            var dynamicState = new PipelineDynamicStateCreateInfo { SType = StructureType.PipelineDynamicStateCreateInfo, DynamicStateCount = 2, PDynamicStates = states };
            var viewports = new PipelineViewportStateCreateInfo { SType = StructureType.PipelineViewportStateCreateInfo, ViewportCount = 1, ScissorCount = 1 };
            var raster = new PipelineRasterizationStateCreateInfo { SType = StructureType.PipelineRasterizationStateCreateInfo, PolygonMode = PolygonMode.Fill, CullMode = CullModeFlags.None, FrontFace = FrontFace.CounterClockwise, LineWidth = 1 };
            var multisample = new PipelineMultisampleStateCreateInfo { SType = StructureType.PipelineMultisampleStateCreateInfo, RasterizationSamples = SampleCountFlags.Count1Bit };
            var blendAttachment = new PipelineColorBlendAttachmentState { ColorWriteMask = ColorComponentFlags.RBit | ColorComponentFlags.GBit | ColorComponentFlags.BBit | ColorComponentFlags.ABit };
            var blend = new PipelineColorBlendStateCreateInfo { SType = StructureType.PipelineColorBlendStateCreateInfo, AttachmentCount = 1, PAttachments = &blendAttachment };
            var pipeline = new GraphicsPipelineCreateInfo
            {
                SType = StructureType.GraphicsPipelineCreateInfo, StageCount = 2, PStages = stages,
                PVertexInputState = &vertexInput, PInputAssemblyState = &assembly, PViewportState = &viewports, PDynamicState = &dynamicState,
                PRasterizationState = &raster, PMultisampleState = &multisample, PColorBlendState = &blend,
                Layout = _pipelineLayout, RenderPass = _pass,
            };
            Check(vk.CreateGraphicsPipelines(device, default, 1, &pipeline, null, out r.Pipeline));
        }
        var created = new CachedPipeline(this, r.Pipeline);
        r.CachedPipeline = created.Retain();
        if (_pipelines.Count >= 32)
        {
            var oldest = _pipelines.First();
            _pipelines.Remove(oldest.Key); oldest.Value.Release();
        }
        _pipelines.Add(pipelineKey, created);
        PipelineCreations++;
        }
        var commandPool = new CommandPoolCreateInfo
        { SType = StructureType.CommandPoolCreateInfo, QueueFamilyIndex = family, Flags = CommandPoolCreateFlags.TransientBit };
        Check(vk.CreateCommandPool(device, &commandPool, null, out r.CommandPool));
        var command = new CommandBufferAllocateInfo
        { SType = StructureType.CommandBufferAllocateInfo, CommandPool = r.CommandPool, Level = CommandBufferLevel.Primary, CommandBufferCount = 1 };
        Check(vk.AllocateCommandBuffers(device, &command, out r.Command));
        observer.Journal.Allocate(r.Command.Handle, r.CommandPool.Handle);
    }

    private void Barrier(CommandBuffer command, VkImage image, ImageLayout from, ImageLayout to,
        AccessFlags source, AccessFlags destination)
    {
        var barrier = new ImageMemoryBarrier
        {
            SType = StructureType.ImageMemoryBarrier, Image = image, OldLayout = from, NewLayout = to,
            SrcAccessMask = source, DstAccessMask = destination,
            SrcQueueFamilyIndex = uint.MaxValue, DstQueueFamilyIndex = uint.MaxValue,
            SubresourceRange = new(ImageAspectFlags.ColorBit, 0, 1, 0, 1),
        };
        observer.Call<VulkanObserver.CmdPipelineBarrierDelegate>("vkCmdPipelineBarrier")(
            command, PipelineStageFlags.AllCommandsBit, PipelineStageFlags.AllCommandsBit, 0, 0, null, 0, null, 1, &barrier);
    }

    private void RecordAndSubmit(Resources r, int width, int height, ImageLayout inputLayout)
    {
        var begin = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo, Flags = CommandBufferUsageFlags.OneTimeSubmitBit };
        Check(observer.Call<VulkanObserver.BeginCommandBufferDelegate>("vkBeginCommandBuffer")(r.Command, &begin));
        var sampledLayout = r.MipLevels > 1 ? ImageLayout.TransferSrcOptimal : ImageLayout.ShaderReadOnlyOptimal;
        Barrier(r.Command, r.Input, inputLayout, sampledLayout,
            AccessFlags.MemoryWriteBit, r.MipLevels > 1 ? AccessFlags.TransferReadBit : AccessFlags.ShaderReadBit);
        if (r.MipLevels > 1) BuildMips(r, width, height);
        Barrier(r.Command, r.Output, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
            0, AccessFlags.ColorAttachmentWriteBit);
        var pass = new RenderPassBeginInfo
        { SType = StructureType.RenderPassBeginInfo, RenderPass = _pass, Framebuffer = r.Framebuffer, RenderArea = new(default, new((uint)width, (uint)height)) };
        vk.CmdBeginRenderPass(r.Command, &pass, SubpassContents.Inline);
        var viewport = new Viewport(0, 0, width, height, 0, 1);
        vk.CmdSetViewport(r.Command, 0, 1, &viewport);
        vk.CmdSetScissor(r.Command, 0, 1, &pass.RenderArea);
        vk.CmdBindPipeline(r.Command, PipelineBindPoint.Graphics, r.Pipeline);
        DescriptorSet* sets = stackalloc DescriptorSet[2] { r.Set, r.ParameterSet };
        vk.CmdBindDescriptorSets(r.Command, PipelineBindPoint.Graphics, _pipelineLayout, 0, 2, sets, 0, null);
        vk.CmdDraw(r.Command, 3, 1, 0, 0);
        vk.CmdEndRenderPass(r.Command);
        Barrier(r.Command, r.Input, sampledLayout, inputLayout,
            r.MipLevels > 1 ? AccessFlags.TransferReadBit : AccessFlags.ShaderReadBit, AccessFlags.MemoryReadBit | AccessFlags.MemoryWriteBit);
        Barrier(r.Command, r.Output, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
            AccessFlags.ColorAttachmentWriteBit, AccessFlags.ShaderReadBit);
        Check(observer.Call<VulkanObserver.EndCommandBufferDelegate>("vkEndCommandBuffer")(r.Command));
        observer.Check();
        var command = r.Command;
        var submit = new SubmitInfo { SType = StructureType.SubmitInfo, CommandBufferCount = 1, PCommandBuffers = &command };
        Check(observer.Call<VulkanObserver.QueueSubmitDelegate>("vkQueueSubmit")(queue, 1, &submit, default));
        observer.Check();
    }

    // Level 0 is a copy of the capture; every later level is a linear 2:1 blit of the one before.
    private void BuildMips(Resources r, int width, int height)
    {
        void Level(uint level, ImageLayout from, ImageLayout to, AccessFlags source, AccessFlags destination, uint count = 1)
        {
            var barrier = new ImageMemoryBarrier
            {
                SType = StructureType.ImageMemoryBarrier, Image = r.Mips, OldLayout = from, NewLayout = to,
                SrcAccessMask = source, DstAccessMask = destination,
                SrcQueueFamilyIndex = uint.MaxValue, DstQueueFamilyIndex = uint.MaxValue,
                SubresourceRange = new(ImageAspectFlags.ColorBit, level, count, 0, 1),
            };
            vk.CmdPipelineBarrier(r.Command, PipelineStageFlags.AllCommandsBit, PipelineStageFlags.AllCommandsBit,
                0, 0, null, 0, null, 1, &barrier);
        }
        var (sourceWidth, sourceHeight) = (width, height);
        for (uint level = 0; level < r.MipLevels; level++)
        {
            var levelWidth = Math.Max(1, width >> (int)level);
            var levelHeight = Math.Max(1, height >> (int)level);
            Level(level, ImageLayout.Undefined, ImageLayout.TransferDstOptimal, 0, AccessFlags.TransferWriteBit);
            var blit = new ImageBlit
            {
                SrcSubresource = new(ImageAspectFlags.ColorBit, level == 0 ? 0 : level - 1, 0, 1),
                DstSubresource = new(ImageAspectFlags.ColorBit, level, 0, 1),
            };
            blit.SrcOffsets.Element1 = new(sourceWidth, sourceHeight, 1);
            blit.DstOffsets.Element1 = new(levelWidth, levelHeight, 1);
            vk.CmdBlitImage(r.Command, level == 0 ? r.Input : r.Mips, ImageLayout.TransferSrcOptimal,
                r.Mips, ImageLayout.TransferDstOptimal, 1, &blit, level == 0 ? Filter.Nearest : Filter.Linear);
            Level(level, ImageLayout.TransferDstOptimal, ImageLayout.TransferSrcOptimal,
                AccessFlags.TransferWriteBit, AccessFlags.TransferReadBit);
            (sourceWidth, sourceHeight) = (levelWidth, levelHeight);
        }
        Level(0, ImageLayout.TransferSrcOptimal, ImageLayout.ShaderReadOnlyOptimal,
            AccessFlags.TransferReadBit, AccessFlags.ShaderReadBit, (uint)r.MipLevels);
    }

    private void CompleteCancelledSegments()
    {
        // Cancellation is exceptional. A queue fence protects already submitted
        // captures; no device/queue idle or CPU pixel transfer is used.
        if (_cancellationFence.Handle == 0)
        {
            var info = new FenceCreateInfo { SType = StructureType.FenceCreateInfo };
            Check(vk.CreateFence(device, &info, null, out _cancellationFence));
            var submit = new SubmitInfo { SType = StructureType.SubmitInfo };
            var submitted = vk.QueueSubmit(queue, 1, &submit, _cancellationFence);
            if (submitted != Result.Success)
            {
                vk.DestroyFence(device, _cancellationFence, null);
                _cancellationFence = default;
                if (submitted == Result.ErrorDeviceLost) session.NotifyVulkanDeviceLost();
                Check(submitted);
            }
        }
        var result = vk.WaitForFences(device, 1, in _cancellationFence, true, 5_000_000_000);
        if (result == Result.ErrorDeviceLost) session.NotifyVulkanDeviceLost();
        else Check(result); // A timeout keeps the fence and frame resources alive for a later drain.
        vk.DestroyFence(device, _cancellationFence, null);
        _cancellationFence = default;
        CancellationFences++;
    }

    public void Dispose()
    {
        lock (_poolGate)
        {
            _disposed = true;
            Trim(long.MaxValue, 0);
        }
        _poolTimer?.Dispose();
        if (LiveBytes != 0) throw new InvalidOperationException("Return effect frame resources before disposing the backend.");
        foreach (var pipeline in _pipelines.Values) pipeline.Release();
        _pipelines.Clear();
        foreach (var sampler in _samplers.Values) vk.DestroySampler(device, sampler, null);
        _samplers.Clear();
        ReleaseLayouts();
        if (_cancellationFence.Handle != 0)
        {
            vk.DestroyFence(device, _cancellationFence, null);
            _cancellationFence = default;
        }
    }

    private static void Check(Result result)
    {
        if (result != Result.Success) throw new InvalidOperationException($"GPU effect Vulkan failure: {result}");
    }

    private sealed class CachedPipeline(VulkanGpuEffect owner, Pipeline pipeline)
    {
        private int _references = 1; // cache ownership; frames own additional references
        internal Pipeline Pipeline => pipeline;
        internal CachedPipeline Retain() { _references++; return this; }
        internal void Release()
        {
            if (--_references == 0) owner.DestroyPipeline(pipeline);
        }
    }
    private void DestroyPipeline(Pipeline pipeline) => vk.DestroyPipeline(device, pipeline, null);

    private sealed class Resources(VulkanGpuEffect owner) : IDisposable
    {
        internal VkImage Input, Output, Mips;
        internal int MipLevels = 1;
        internal readonly List<Texture> Textures = [];
        internal readonly List<UniformBuffer> Uniforms = [];
        internal readonly List<ImageView> Views = [];
        internal readonly List<ShaderModule> Shaders = [];
        internal SkiaGraphiteSession.VulkanTarget? InputTarget;
        internal SkiaGraphiteSession.VulkanImage? OutputImage;
        internal DescriptorPool DescriptorPool;
        internal DescriptorSet Set;
        internal DescriptorSet ParameterSet;
        internal Framebuffer Framebuffer;
        internal Pipeline Pipeline;
        internal CachedPipeline? CachedPipeline;
        internal CommandPool CommandPool;
        internal CommandBuffer Command;
        private bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            InputTarget?.Dispose();
            OutputImage?.Dispose();
            owner.Release(this);
            disposed = true;
        }
    }

    private void Release(Resources r)
    {
        if (r.CommandPool.Handle != 0)
        {
            observer.Journal.FreePool(r.CommandPool.Handle);
            vk.DestroyCommandPool(device, r.CommandPool, null);
        }
        if (r.Pipeline.Handle != 0 && r.CachedPipeline is null) vk.DestroyPipeline(device, r.Pipeline, null);
        if (r.Framebuffer.Handle != 0) vk.DestroyFramebuffer(device, r.Framebuffer, null);
        if (r.DescriptorPool.Handle != 0) vk.DestroyDescriptorPool(device, r.DescriptorPool, null);
        foreach (var shader in r.Shaders) vk.DestroyShaderModule(device, shader, null);
        foreach (var view in r.Views) vk.DestroyImageView(device, view, null);
        Return(r.Textures, r.Uniforms);
        r.CachedPipeline?.Release();
    }

    // A lease stays with its frame until completion, including cancellation.
    private UniformBuffer RentUniform(int size)
    {
        lock (_poolGate)
        {
            for (var i = _uniforms.Count - 1; i >= 0; i--)
            {
                var candidate = _uniforms[i];
                if (candidate.Size != size || candidate.Bytes > Remaining) continue;
                _uniforms.RemoveAt(i);
                Interlocked.Add(ref _pooledBytes, -candidate.Bytes);
                return candidate;
            }
        }
        vk.GetPhysicalDeviceProperties(physical, out var limits);
        if (size > limits.Limits.MaxUniformBufferRange)
            throw new NotSupportedException("Effect uniform exceeds the physical device limit.");
        var info = new BufferCreateInfo { SType = StructureType.BufferCreateInfo, Size = (ulong)size, Usage = BufferUsageFlags.UniformBufferBit };
        Check(vk.CreateBuffer(device, &info, null, out var buffer));
        DeviceMemory memory = default;
        try
        {
            vk.GetBufferMemoryRequirements(device, buffer, out var requirements);
            if (requirements.Size > (ulong)Remaining) throw new NotSupportedException("Effect buffer budget exceeded.");
            if (LiveBytes + (long)requirements.Size > LiveLimit)
                lock (_poolGate) Trim(long.MaxValue, 0);
            vk.GetPhysicalDeviceMemoryProperties(physical, out var memoryProperties);
            const MemoryPropertyFlags required = MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit;
            uint type = uint.MaxValue;
            for (uint i = 0; i < memoryProperties.MemoryTypeCount; i++)
                if ((requirements.MemoryTypeBits & (1u << (int)i)) != 0 &&
                    (memoryProperties.MemoryTypes[(int)i].PropertyFlags & required) == required) { type = i; break; }
            if (type == uint.MaxValue) throw new NotSupportedException("No host coherent uniform memory.");
            var allocation = new MemoryAllocateInfo { SType = StructureType.MemoryAllocateInfo, AllocationSize = requirements.Size, MemoryTypeIndex = type };
            Check(vk.AllocateMemory(device, &allocation, null, out memory));
            Check(vk.BindBufferMemory(device, buffer, memory, 0));
            AddLive((long)requirements.Size);
            return new(buffer, memory, size, (long)requirements.Size);
        }
        catch
        {
            vk.DestroyBuffer(device, buffer, null);
            if (memory.Handle != 0) vk.FreeMemory(device, memory, null);
            throw;
        }
    }

    private DescriptorBufferInfo Uniform(Resources r, ReadOnlySpan<byte> bytes)
    {
        var size = Math.Max(16, bytes.Length);
        var lease = RentUniform(size);
        r.Uniforms.Add(lease);
        ChargeFrame(lease.Bytes);
        var memory = lease.Memory;
        void* mapped;
        Check(vk.MapMemory(device, memory, 0, (ulong)size, 0, &mapped));
        try
        {
            var destination = new Span<byte>(mapped, size);
            destination.Clear();
            bytes.CopyTo(destination);
        }
        finally { vk.UnmapMemory(device, memory); }
        return new DescriptorBufferInfo(lease.Buffer, 0, (ulong)size);
    }
}
