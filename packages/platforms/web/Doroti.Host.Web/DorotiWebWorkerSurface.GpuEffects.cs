using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using Doroti.Skia.Rendering;
using Doroti.Skia.RuntimeEffects;
using Doroti.Ui;
using SkiaSharp;

namespace Doroti.Host.Web;

public static partial class DorotiWebWorkerSurface
{
    // Programs an app asked to prepare, by content hash. The UI thread adds them; the
    // render owner starts them after a paint and completes them when the browser has
    // built them. Started ones go back to waiting when the GPU context is released.
    private static readonly object EffectPreparationGate = new();
    private static readonly Dictionary<string, EffectPreparation> EffectPreparations = [];

    private sealed class EffectPreparation(GpuEffectProgram program)
    {
        internal GpuEffectProgram Program => program;
        internal TaskCompletionSource Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Started;
    }

    internal static Task PrepareGpuEffect(GpuEffectProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        lock (EffectPreparationGate)
        {
            if (!EffectPreparations.TryGetValue(program.ContentHash, out var preparation))
                EffectPreparations.Add(program.ContentHash, preparation = new(program));
            return preparation.Done.Task;
        }
    }

    // On the render owner after a frame is flushed, so the browser takes that frame
    // before it starts compiling.
    private static void StartEffectPreparations()
    {
        List<EffectPreparation>? start = null;
        lock (EffectPreparationGate)
        {
            foreach (var preparation in EffectPreparations.Values)
                if (!preparation.Started) { preparation.Started = true; (start ??= []).Add(preparation); }
        }
        if (start is null) return;
        foreach (var preparation in start)
        {
            var program = preparation.Program;
            bool ready;
            try
            {
                var variant = program.GetVariant(_graphiteRecorder is null ? "webgl2-fragment" : "webgpu-fragment");
                ready = PrepareBrowserEffect(program.ContentHash, Encoding.UTF8.GetString(variant.Vertex),
                    Encoding.UTF8.GetString(variant.Fragment), variant.EntryPoint);
            }
            // No variant for this backend: the draw reports it.
            catch (NotSupportedException) { ready = true; }
            // The browser's GPU owner is not ready yet, or was lost: try after the next paint.
            catch (JSException)
            {
                lock (EffectPreparationGate) preparation.Started = false;
                continue;
            }
            if (ready) CompleteEffectPreparation(program.ContentHash);
        }
    }

    // Only a program the app asked to prepare can be pending in the browser.
    private static bool IsPreparing(string key)
    {
        lock (EffectPreparationGate) return EffectPreparations.ContainsKey(key);
    }

    private static void RestartEffectPreparations()
    {
        lock (EffectPreparationGate)
            foreach (var preparation in EffectPreparations.Values) preparation.Started = false;
    }

    private static void CompleteEffectPreparation(string key)
    {
        EffectPreparation? preparation;
        lock (EffectPreparationGate)
            if (!EffectPreparations.Remove(key, out preparation)) return;
        preparation.Done.TrySetResult();
    }

    /// <summary>The browser finished building a prepared program. A frame that skipped it
    /// is painted again.</summary>
    [JSExport]
    public static void MarkBrowserEffectReady(string key)
    {
        CompleteEffectPreparation(key);
        RequestPresent();
    }

    private sealed class EffectPendingException(string assetId)
        : Exception($"GPU effect '{assetId}' is still being prepared.");

    private sealed class BrowserGpuEffectBackend : ISkiaGpuEffectBackend
    {
        // A program still being prepared is skipped quietly; the browser repaints when it is ready.
        public bool TryHandleFailure(GpuEffectProgram program, Exception error) =>
            error is EffectPendingException
            || (_graphiteRecorder is null && _context is not null
                && error is JSException or NotSupportedException or ArgumentException or InvalidOperationException
                && ReportWebGlEffectFailure(program.AssetId, error.Message));

        public void Draw(SKCanvas destination, int width, int height, Action<SKCanvas> capture,
            GpuEffectProgram program, GpuEffectParameters parameters, float logicalWidth = 0, float logicalHeight = 0)
        {
            var variant = program.GetVariant(_graphiteRecorder is null ? "webgl2-fragment" : "webgpu-fragment");
            if (parameters.Bytes.Length != program.ParameterByteCount)
                throw new ArgumentException("GPU effect parameter ABI mismatch.");
            // Before anything is captured, so that skipping leaves the destination as it was.
            if (IsPreparing(program.ContentHash) && BrowserEffectPending(program.ContentHash))
                throw new EffectPendingException(program.AssetId);
            using var allocation = AllocateBrowserEffect(width, height, program.ResolveInputMipLevels(width, height));
            var token = allocation.GetPropertyAsInt32("token");
            var wrappers = new EffectWrappers();
            SKImage? image = null;
            var retained = false;
            try
            {
                SKSurface input;
                using var color = SKColorSpace.CreateSrgb();
                if (_graphiteRecorder is not null)
                {
                    var inputTexture = SKGraphiteBackendTexture.CreateDawn(allocation.GetPropertyAsInt32("input"))
                        ?? throw new InvalidOperationException("Cannot wrap Dawn effect input.");
                    wrappers.Items.Add(inputTexture);
                    var outputTexture = SKGraphiteBackendTexture.CreateDawn(allocation.GetPropertyAsInt32("output"))
                        ?? throw new InvalidOperationException("Cannot wrap Dawn effect output.");
                    wrappers.Items.Add(outputTexture);
                    input = SkiaGpuSurfaces.Register(SKSurface.Create(_graphiteRecorder, inputTexture, SKColorType.Rgba8888)
                        ?? throw new InvalidOperationException("Cannot create Dawn effect input surface."), _graphiteRecorder);
                    wrappers.Items.Add(input);
                    image = SKImage.FromTexture(_graphiteRecorder, outputTexture, SKColorType.Rgba8888, SKAlphaType.Premul, color);
                }
                else
                {
                    _context!.ResetContext(GRGlBackendState.All);
                    GRBackendTexture Texture(string name)
                    {
                        var texture = new GRBackendTexture(width, height, false,
                            new GRGlTextureInfo(0x0DE1, (uint)allocation.GetPropertyAsInt32(name), SKColorType.Rgba8888.ToGlSizedFormat()));
                        wrappers.Items.Add(texture);
                        return texture;
                    }
                    var inputTexture = Texture("input");
                    var outputTexture = Texture("output");
                    input = SKSurface.Create(_context, inputTexture, GRSurfaceOrigin.TopLeft, SKColorType.Rgba8888)
                        ?? throw new InvalidOperationException("Cannot wrap WebGL effect input.");
                    wrappers.Items.Add(input);
                    image = SKImage.FromTexture(_context, outputTexture, GRSurfaceOrigin.TopLeft,
                        SKColorType.Rgba8888, SKAlphaType.Premul, color);
                }
                if (image is null) throw new InvalidOperationException("Cannot wrap GPU effect output image.");
                BrowserTextureImages.Add(token, new(token, image, wrappers));
                retained = true;
                capture(input.Canvas);
                input.Canvas.Flush();
                if (_graphiteRecorder is not null)
                {
                    using var segment = _graphiteRecorder.Snap()
                        ?? throw new InvalidOperationException("GPU effect capture did not produce a Dawn recording.");
                    if (_graphiteContext!.InsertRecording(segment) != SKGraphiteInsertStatus.Success ||
                        !_graphiteContext.Submit(new SKGraphiteSubmitInfo { Sync = false }))
                        throw new InvalidOperationException("GPU effect Dawn capture submission failed.");
                    SkiaGpuSurfaces.CompleteRecording(_graphiteRecorder, discarded: false);
                }
                else _context!.Flush();
                // The browser only reads these bytes, and copies them before the call returns.
                var bytes = MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(parameters.Bytes), parameters.Bytes.Length);
                var effectWidth = logicalWidth > 0 ? logicalWidth : width;
                var effectHeight = logicalHeight > 0 ? logicalHeight : height;
                var linear = program.InputFilter == GpuEffectInputFilter.Linear;
                if (!ExecuteBrowserEffect(token, program.ContentHash, bytes, parameters.Time, parameters.DeltaTime,
                        effectWidth, effectHeight, linear))
                {
                    // The sources and the reflection can be several hundred kilobytes. The browser
                    // keeps them from the first draw on, so later draws send the key alone.
                    RegisterBrowserEffect(program.ContentHash, Encoding.UTF8.GetString(variant.Vertex),
                        Encoding.UTF8.GetString(variant.Fragment), variant.EntryPoint, variant.BindingMetadata);
                    if (!ExecuteBrowserEffect(token, program.ContentHash, bytes, parameters.Time, parameters.DeltaTime,
                            effectWidth, effectHeight, linear))
                        throw new InvalidOperationException($"GPU effect '{program.AssetId}' could not be registered.");
                }
                _context?.ResetContext(GRGlBackendState.All);
                destination.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
            }
            finally
            {
                if (!retained) { image?.Dispose(); wrappers.Dispose(); }
                // Worker flushRetired inserts its fence after the final Skia flush,
                // including a failed frame. The managed wrappers live to that fence.
                RetireBrowserTexture(token);
                _context?.ResetContext(GRGlBackendState.All);
            }
        }
    }

    private sealed class EffectWrappers : IDisposable
    {
        internal readonly List<IDisposable> Items = [];
        public void Dispose()
        {
            for (var i = Items.Count - 1; i >= 0; i--) Items[i].Dispose();
            Items.Clear();
        }
    }

    [JSImport("allocateEffect", "doroti-textures")]
    private static partial JSObject AllocateBrowserEffect(int width, int height, int mipLevels);

    [JSImport("reportWebGlEffectFailure", "doroti-textures")]
    private static partial bool ReportWebGlEffectFailure(string assetId, string reason);

    [JSImport("prepareEffect", "doroti-textures")]
    private static partial bool PrepareBrowserEffect(string key, string vertex, string fragment, string entry);

    [JSImport("effectPending", "doroti-textures")]
    private static partial bool BrowserEffectPending(string key);

    [JSImport("registerEffect", "doroti-textures")]
    private static partial void RegisterBrowserEffect(string key, string vertex, string fragment, string entry, string metadata);

    [JSImport("executeEffect", "doroti-textures")]
    private static partial bool ExecuteBrowserEffect(int token, string key,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> parameters, double time, double deltaTime,
        double logicalWidth, double logicalHeight, bool linear);
}
