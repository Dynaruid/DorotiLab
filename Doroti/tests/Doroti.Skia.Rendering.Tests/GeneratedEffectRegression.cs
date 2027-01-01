using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Doroti.Framework.Widgets;
using Doroti.Hosting;
using Doroti.Material;
using Doroti.Skia.Rendering;
using Doroti.Skia.Rendering.Generated;
using Doroti.Skia.Rendering.Tests.Generated;
using Doroti.Skia.RuntimeEffects;
using Doroti.Ui;
using SkiaSharp;

/// <summary>
/// Effects generated from WGSL, drawn by SkiaSharp. The first four are the compiler's
/// own fixtures, built into this assembly the way an application's effects are; the
/// rest are the programs the framework packages carry.
/// </summary>
internal static class GeneratedEffectRegression
{
    private static readonly Assembly Tests = typeof(GeneratedEffectRegression).Assembly;
    private static readonly SKSamplingOptions Nearest = new(SKFilterMode.Nearest);

    internal static void Run()
    {
        PaintWithoutChildren();
        FilterWithPaddedUniforms();
        FilterWithTwoChildren();
        OneKernelForBothTargets();
        CorruptedProgramIsRefusedAndTheNextOneDraws();
        AbiIsHeldAtLoadAndAfterCompilation();
        ApplicationShaderList();
        TestbedRegistersItsShaderUnderEveryManifest();
        RenderingDescriptorsAndBindings();
        RenderingPasses();
        FlutterPortedEffects();
        LoaderReadsBothDescriptorVersions();
        Console.WriteLine("PASS: generated effects with 0, 1 and 2 children, padded uniforms, one kernel for Skia and GPU, "
            + "refused programs, descriptor versions, the application shader list, the Testbed's eleven manifests, "
            + "and the bindings of the five framework effects");
    }

    // Aurora: three floats, no child, the point as it is.
    private static void PaintWithoutChildren()
    {
        Check(AuroraShader.USizeIndex == 0 && AuroraShader.UPhaseIndex == 2 && AuroraShader.FloatCount == 3
            && AuroraShader.ChildCount == 0 && AuroraShader.Usage == "paint", "Aurora binds uSize at 0 and uPhase at 2");
        var program = Program(AuroraShader.ResourceName);
        byte[] Draw(double phase)
        {
            var fragment = program.fragmentShader();
            AuroraShader.SetUSize(fragment, 16, 8);
            AuroraShader.SetUPhase(fragment, phase);
            Check(Floats(fragment).SequenceEqual([16, 8, phase]), "Aurora's setters write floats 0, 1 and 2");
            using var shader = DorotiSkiaRuntimeEffects.CreateShader(Snapshot(fragment), NoImage);
            return Pixels(shader, 16, 8);
        }
        foreach (var phase in new[] { 0.0, 0.8, 2.4 })
        {
            var pixels = Draw(phase);
            for (var y = 0; y < 8; y++)
            for (var x = 0; x < 16; x++)
            {
                var u = (x + .5f) / 16;
                var v = (y + .5f) / 8;
                Near(pixels, 16, x, y, u, .35f + .35f * MathF.Sin((float)phase + u * 6.2831853f), v, 1, $"Aurora phase {phase}");
            }
        }
        Check(!Draw(0).AsSpan().SequenceEqual(Draw(0.8)), "the phase changes what Aurora draws");
    }

    // vec3f is padded in WGSL; Skia's floats follow one another.
    private static void FilterWithPaddedUniforms()
    {
        Check(PaddedFilterShader.SizeIndex == 0 && PaddedFilterShader.TintIndex == 2 && PaddedFilterShader.ShiftIndex == 5
            && PaddedFilterShader.GainIndex == 7 && PaddedFilterShader.FloatCount == 8 && PaddedFilterShader.SourceChild == 0,
            "padding in the WGSL block leaves no gap in Skia's floats");
        Check(typeof(PaddedFilterShader).GetMethod("SetSize") is null && typeof(PaddedFilterShader).GetMethod("SetSource") is null,
            "the filter's size and its first child are bound by the renderer, not by a setter");
        using var input = Pattern(6, 4, (x, y) => new SKColor((byte)(40 * x + 10), (byte)(50 * y + 20), (byte)(200 - 30 * x)));
        var fragment = Program(PaddedFilterShader.ResourceName).fragmentShader();
        PaddedFilterShader.SetTint(fragment, .5, 1, .25);
        PaddedFilterShader.SetShift(fragment, 1, 0);
        PaddedFilterShader.SetGain(fragment, 1);
        Check(Floats(fragment).SequenceEqual([0, 0, .5, 1, .25, 1, 0, 1]), "the padded filter's setters keep the float order");
        using var shader = DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), input, Nearest, NoImage,
            inputTileMode: SKShaderTileMode.Clamp);
        var pixels = Pixels(shader, 6, 4);
        for (var y = 0; y < 4; y++)
        for (var x = 0; x < 6; x++)
        {
            // Shifted one pixel to the right, clamped at the edge.
            var from = Math.Min(x + 1, 5);
            Near(pixels, 6, x, y, (40 * from + 10) / 255f * .5f, (50 * y + 20) / 255f, (200 - 30 * from) / 255f * .25f, 1,
                "padded filter");
        }
    }

    // Two children of different sizes and colours stay in their declared order.
    private static void FilterWithTwoChildren()
    {
        Check(TwoChildrenShader.LowerChild == 0 && TwoChildrenShader.UpperChild == 1 && TwoChildrenShader.ChildCount == 2,
            "children keep the order of the definition");
        using var lower = Pattern(8, 8, (x, y) => new SKColor((byte)(30 * x), (byte)(30 * y), 10));
        using var upper = Pattern(4, 4, (x, y) => new SKColor(5, 200, (byte)(60 * x + 10 * y)));
        var fragment = Program(TwoChildrenShader.ResourceName).fragmentShader();
        TwoChildrenShader.SetLowerScale(fragment, 1, 1);
        TwoChildrenShader.SetUpperScale(fragment, .5, .5);
        TwoChildrenShader.SetSplit(fragment, 4);
        using var shader = DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), lower, Nearest, NoImage,
            inputTileMode: SKShaderTileMode.Clamp, additionalInputs: [upper]);
        var pixels = Pixels(shader, 8, 8);
        for (var y = 0; y < 8; y++)
        for (var x = 0; x < 8; x++)
        {
            if (x < 4) Near(pixels, 8, x, y, 30 * x / 255f, 30 * y / 255f, 10 / 255f, 1, "lower child");
            else Near(pixels, 8, x, y, 5 / 255f, 200 / 255f, (60 * (x / 2) + 10 * (y / 2)) / 255f, 1, "upper child");
        }
        Throws<InvalidDataException>(() => DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), lower, Nearest,
            NoImage, additionalInputs: []).Dispose(), "a filter with two children refuses to draw with one");
    }

    // The same kernel function is the Skia program and the body of the GPU fragment.
    private static void OneKernelForBothTargets()
    {
        using var input = Pattern(6, 3, (x, y) => new SKColor((byte)(40 * x), (byte)(255 - 40 * x), (byte)(80 * y)));
        var fragment = Program(MixedShader.ResourceName).fragmentShader();
        MixedShader.SetTint(fragment, 1, .5, .25);
        MixedShader.SetGain(fragment, .5);
        using var shader = DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), input, Nearest, NoImage,
            inputTileMode: SKShaderTileMode.Clamp);
        var pixels = Pixels(shader, 6, 3);
        for (var y = 0; y < 3; y++)
        for (var x = 0; x < 6; x++)
        {
            float Mean(Func<int, float> channel) =>
                (channel(Math.Max(x - 1, 0)) + channel(x) + channel(Math.Min(x + 1, 5))) / 3;
            // Premultiplied: the gain scales alpha with the colour.
            Near(pixels, 6, x, y, Mean(i => 40 * i / 255f) * .5f, Mean(i => (255 - 40 * i) / 255f) * .5f * .5f,
                80 * y / 255f * .25f * .5f, .5f, "mixed kernel");
        }
        var gpu = global::Doroti.Generated.Effects.Mixed;
        Check(gpu.ParameterByteCount == 32 && gpu.InputFilter == GpuEffectInputFilter.Linear, "the GPU block keeps WGSL's 32 padded bytes");
        foreach (var profile in new[] { "vulkan-fragment", "metal-fragment", "webgpu-fragment", "webgl2-fragment" })
        {
            var variant = gpu.GetVariant(profile);
            Check(variant.Vertex.Length > 0 && variant.Fragment.Length > 0 && variant.EntryPoint.Length > 0,
                $"{profile} has a vertex and a fragment program");
        }
        var parameters = new global::Doroti.Generated.MixedParameters { p_tint_0 = 1, p_tint_1 = .5f, p_tint_2 = .25f, p_gain = .5f };
        var bytes = parameters.Snapshot().Bytes.ToArray();
        Check(bytes.Length == 32 && BitConverter.ToSingle(bytes, 16) == 1 && BitConverter.ToSingle(bytes, 20) == .5f
            && BitConverter.ToSingle(bytes, 24) == .25f && BitConverter.ToSingle(bytes, 28) == .5f,
            "the GPU parameters sit at their WGSL offsets, apart from Skia's float indices 2 to 5");
        Check(MixedShader.TintIndex == 2 && MixedShader.GainIndex == 5, "Skia's floats for the same block are contiguous");
    }

    private static void CorruptedProgramIsRefusedAndTheNextOneDraws()
    {
        var source = Text(AuroraShader.ResourceName);
        var entries = DorotiSkiaRuntimeEffects.CompiledCacheEntryCountForValidation;
        foreach (var broken in new[]
        {
            source.Replace("half4 main", "half4 mian"),
            source[..(source.Length / 2)],
            source.Replace("float4", "float5"),
        })
        {
            Check(broken != source, "the corruption changes the program");
            var fragment = FragmentProgram.fromSource(broken, "corrupted-aurora").fragmentShader();
            AuroraShader.SetUSize(fragment, 4, 4);
            for (var attempt = 0; attempt < 2; attempt++)
                Throws<InvalidDataException>(() => DorotiSkiaRuntimeEffects.CreateShader(Snapshot(fragment), NoImage).Dispose(),
                    "a corrupted program is refused each time it is asked for");
        }
        Check(DorotiSkiaRuntimeEffects.CompiledCacheEntryCountForValidation == entries, "a refused program leaves nothing in the effect cache");
        var good = Program(AuroraShader.ResourceName).fragmentShader();
        AuroraShader.SetUSize(good, 4, 4);
        AuroraShader.SetUPhase(good, 1);
        using var shader = DorotiSkiaRuntimeEffects.CreateShader(Snapshot(good), NoImage);
        var pixels = Pixels(shader, 4, 4);
        Near(pixels, 4, 1, 2, .375f, .35f + .35f * MathF.Sin(1 + .375f * 6.2831853f), .625f, 1, "the sound program after refused ones");
    }

    private static void AbiIsHeldAtLoadAndAfterCompilation()
    {
        var source = Text(TwoChildrenShader.ResourceName);
        var abi = new FragmentProgramAbi(TwoChildrenShader.Uniforms, TwoChildrenShader.Samplers);
        abi.VerifySource(source, "two-children");
        // A stale asset under the same key: a uniform renamed, retyped, reordered or missing, or another child.
        foreach (var (from, to) in new[]
        {
            ("uniform float split;", "uniform float divide;"),
            ("uniform float split;", "uniform float2 split;"),
            ("uniform float split;", ""),
            ("uniform shader upper;", ""),
            ("uniform shader upper;", "uniform shader other;"),
        })
        {
            Check(source.Contains(from), $"the generated program declares '{from}'");
            Throws<InvalidDataException>(() => FragmentProgram.fromRegisteredSource(source.Replace(from, to), "stale", abi),
                $"a program without '{from}' is refused when it is loaded");
        }
        var lower = source.IndexOf("uniform shader lower;", StringComparison.Ordinal);
        var swapped = source.Replace("uniform shader lower;", "uniform shader UPPER_;").Replace("uniform shader upper;", "uniform shader lower;")
            .Replace("uniform shader UPPER_;", "uniform shader upper;");
        Check(lower >= 0 && swapped != source, "the children can be declared the other way round");
        Throws<InvalidDataException>(() => FragmentProgram.fromRegisteredSource(swapped, "swapped", abi), "children in another order are refused");
        Throws<ArgumentException>(() => new FragmentProgramAbi([], [new("a", 1)]), "sampler indices count up from 0");

        // The text reader and the compiler must agree: a declaration only the compiler sees is refused before drawing.
        var hidden = new FragmentProgramAbi([new("uSize", "float2")], []);
        var program = FragmentProgram.fromRegisteredSource(
            // Two declarations on one line: the reader takes the first, the compiler both.
            Text(AuroraShader.ResourceName).Replace("uniform float2 uSize;\nuniform float uPhase;", "uniform float2 uSize; uniform float uPhase;"),
            "split-declaration", hidden);
        var fragment = program.fragmentShader();
        Throws<InvalidDataException>(() => DorotiSkiaRuntimeEffects.CreateShader(Snapshot(fragment), NoImage).Dispose(),
            "a uniform the compiler finds and the reader does not is refused");
        Throws<InvalidDataException>(() => DorotiSkiaRuntimeEffects.CreateShader(Snapshot(fragment), NoImage).Dispose(),
            "and refused again, though the effect itself is cached");
    }

    // The list the build embeds for an application, merged into the platform manifest.
    private static void ApplicationShaderList()
    {
        static DorotiApplicationManifest Manifest(params DorotiEmbeddedResource[] resources) =>
            new("doroti.application-capabilities/v1", "test", "win-x64", resources, []);
        using (var boundary = DorotiApplicationBoundary.Create(Manifest(), Tests))
        {
            var keys = boundary.Manifest.Resources.Select(resource => resource.Key).Order(StringComparer.Ordinal).ToArray();
            Check(keys.SequenceEqual(["shaders/aurora.sksl", "shaders/mixed.sksl", "shaders/padded_filter.sksl", "shaders/two_children.sksl"]),
                "every generated Skia program of the assembly is registered under its key");
            Check(AuroraShader.AssetKey == "shaders/aurora.sksl", "the binding names the key the list registers");
            var bytes = boundary.ApplicationResources.LoadAsync(AuroraShader.AssetKey).AsTask().GetAwaiter().GetResult();
            Check(Sha(bytes.ToArray()) == AuroraShader.PackagedSha256 && bytes.Length == AuroraShader.PackagedLength,
                "the registered key loads the packaged program, whose hash and length the binding states");
            using var window = boundary.CreateWindowBoundary([]);
            Check(window.Manifest.Resources.Length == 4, "a window boundary shares the merged list instead of merging again");
        }
        using (var plain = DorotiApplicationBoundary.Create(Manifest(), typeof(SkiaSceneRenderer).Assembly))
            Check(plain.Manifest.Resources.Length == 0, "an assembly without the list is left as it is");
        Throws<InvalidDataException>(() => DorotiApplicationBoundary.Create(
            Manifest(new DorotiEmbeddedResource("shaders/aurora.sksl", "shader", null, null, AuroraShader.ResourceName, AuroraShader.PackagedSha256, AuroraShader.PackagedLength)),
            Tests).Dispose(), "a manifest that still lists a generated shader by hand is refused");

        var program = Resource(AuroraShader.ResourceName);
        string List(string key = "shaders/aurora.sksl", string kind = "shader", string name = "aurora", string? sha = null, long? length = null,
            string schema = DorotiGeneratedShaderAssets.CurrentSchemaVersion, bool twice = false)
        {
            var entry = $$"""{"key":"{{key}}","kind":"{{kind}}","embeddedResourceName":"{{name}}","sha256":"{{sha ?? Sha(program)}}","length":{{length ?? program.Length}}}""";
            return $$"""{"schemaVersion":"{{schema}}","resources":[{{entry}}{{(twice ? "," + entry : "")}}]}""";
        }
        using (var sound = DorotiApplicationBoundary.Create(Manifest(), new ListedAssembly(List(), program)))
            Check(sound.Manifest.Resources.Single().EmbeddedResourceName == "aurora", "a list that describes its assembly is accepted");
        foreach (var (list, why) in new[]
        {
            (List(twice: true), "a key listed twice"),
            (List(name: "missing"), "a resource that is not embedded"),
            (List(sha: new string('0', 64)), "bytes with another hash"),
            (List(length: program.Length + 1), "bytes of another length"),
            (List(kind: "font"), "an entry that is not a shader"),
            (List(key: ""), "an entry without a key"),
            (List(schema: "doroti.generated-shader-assets/v9"), "a list of an unknown version"),
        })
            Throws<InvalidDataException>(() => DorotiApplicationBoundary.Create(Manifest(), new ListedAssembly(list, program)).Dispose(), why + " is refused");
    }

    // The Testbed as its own build made it: one application assembly, read with each of
    // the manifests its runners embed. None of them names the shader; the assembly does.
    private static void TestbedRegistersItsShaderUnderEveryManifest()
    {
        var application = Assembly.Load("DorotiTestbedApp");
        var binding = application.GetType("Doroti.Generated.AuroraShader", throwOnError: true)!;
        T Constant<T>(string name) => (T)binding.GetField(name, BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;
        var key = Constant<string>("AssetKey");
        var manifests = Directory.GetFiles("samples/DorotiTestbedApp", "application-manifest*.json", SearchOption.AllDirectories)
            .Select(path => path.Replace('\\', '/'))
            .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/"))
            .Order(StringComparer.Ordinal).ToArray();
        Check(manifests.Length == 11 && manifests.Count(path => path.EndsWith("/application-manifest.json", StringComparison.Ordinal)) == 7,
            $"the Testbed has seven default and four RID-specific manifests ({manifests.Length} found)");
        var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        byte[]? program = null;
        foreach (var path in manifests)
        {
            var manifest = System.Text.Json.JsonSerializer.Deserialize<DorotiApplicationManifest>(File.ReadAllBytes(path), options)!;
            // The Web manifest has no resource of its own left; the others keep their two.
            Check(manifest.Resources.All(resource => resource.Kind != "shader" && !resource.Key.EndsWith(".sksl", StringComparison.Ordinal)),
                $"{path} names no shader by hand");
            // Native plugin handlers and view factories belong to a runner; resources do not.
            using var boundary = DorotiApplicationBoundary.Create(manifest with { Plugins = [], PlatformViews = [] }, application);
            var shader = boundary.Manifest.Resources.Single(resource => resource.Kind == "shader");
            Check(shader.Key == key && shader.EmbeddedResourceName == Constant<string>("ResourceName")
                && shader.Sha256 == Constant<string>("PackagedSha256") && shader.Length == Constant<int>("PackagedLength"),
                $"{path}: the assembly's list registers {key} as the binding describes it");
            Check(boundary.Manifest.Resources.Length == manifest.Resources.Length + 1, $"{path}: nothing else is added or dropped");
            var bytes = boundary.ApplicationResources.LoadAsync(key).AsTask().GetAwaiter().GetResult().ToArray();
            Check(Sha(bytes) == shader.Sha256, $"{path}: the registered key loads the generated program");
            program ??= bytes;
            Check(bytes.AsSpan().SequenceEqual(program), $"{path}: every runner resolves the same program from the same assembly");
        }

        // What FragmentProgram.fromAsset is given for this key, drawn through the Testbed's own binding.
        var loaded = FragmentProgram.fromSource(Encoding.UTF8.GetString(program!), key);
        byte[] Draw(double phase)
        {
            var fragment = loaded.fragmentShader();
            binding.GetMethod("SetUSize")!.Invoke(null, [fragment, 16d, 8d]);
            binding.GetMethod("SetUPhase")!.Invoke(null, [fragment, phase]);
            using var shader = DorotiSkiaRuntimeEffects.CreateShader(Snapshot(fragment), NoImage);
            return Pixels(shader, 16, 8);
        }
        var still = Draw(0);
        var moved = Draw(0.8);
        Check(still.AsSpan().SequenceEqual(Draw(0)) && !still.AsSpan().SequenceEqual(moved), "the Testbed's Aurora draws the same at one phase and differently at another");
        for (var x = 0; x < 16; x++)
        {
            var u = (x + .5f) / 16;
            Near(moved, 16, x, 3, u, .35f + .35f * MathF.Sin(.8f + u * 6.2831853f), 3.5f / 8, 1, "the Testbed's Aurora at phase 0.8");
        }
    }

    // The order the renderer has always bound its floats in, now written by generated setters.
    private static void RenderingDescriptorsAndBindings()
    {
        RenderingShaderAssets.Register();
        RenderingShaderAssets.Register();
        Descriptor("rendering.variable-blur", typeof(SkiaSceneRenderer).Assembly, "Doroti.Skia.Rendering.Shaders.variable_blur.sksl",
            "Doroti/src/Doroti.Skia.Rendering/Shaders/variable_blur.wgsl", "image-filter", null,
            [("size", "float2"), ("ramp", "float3"), ("sigmas", "float2"), ("axis", "float2"), ("samples", "float"), ("fastKernel", "float")],
            ["inputImage"], ["android", "windows", "ios", "macos", "maccatalyst", "linux", "web"]);
        Descriptor("rendering.kawase-blur", typeof(SkiaSceneRenderer).Assembly, "Doroti.Skia.Rendering.Shaders.kawase_blur.sksl",
            "Doroti/src/Doroti.Skia.Rendering/Shaders/kawase_blur.wgsl", "image-filter", null,
            [("size", "float2"), ("ratio", "float2"), ("upsample", "float")],
            ["inputImage"], ["android", "windows", "ios", "macos", "maccatalyst", "linux", "web"]);
        Descriptor("rendering.variable-blur-stage", typeof(SkiaSceneRenderer).Assembly, "Doroti.Skia.Rendering.Shaders.variable_blur_stage.sksl",
            "Doroti/src/Doroti.Skia.Rendering/Shaders/variable_blur_stage.wgsl", "image-filter", null,
            [("size", "float2"), ("ramp", "float3"), ("sigmas", "float2"), ("interval", "float2"), ("lowerRatio", "float2"),
                ("upperRatio", "float2"), ("lastInterval", "float"), ("firstInterval", "float"), ("lowerOffset", "float2")],
            ["inputImage", "upperImage"], ["android", "windows", "ios", "macos", "maccatalyst", "linux", "web"]);

        Check(VariableBlurShader.FloatCount == 11 && VariableBlurShader.RampIndex == 2 && VariableBlurShader.SigmasIndex == 5
            && VariableBlurShader.AxisIndex == 7 && VariableBlurShader.SamplesIndex == 9 && VariableBlurShader.FastKernelIndex == 10,
            "the Gaussian pass keeps size, ramp, sigmas, axis, samples, fastKernel");
        var gaussian = FrameworkShaderLoader.LoadEmbeddedProgram(VariableBlurShader.FrameworkId).fragmentShader();
        typeof(SkiaSceneRenderer).GetMethod("BindVariableBlurPass", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [gaussian, new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }]);
        Check(Floats(gaussian).SequenceEqual([0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9]), "the renderer's nine values land on floats 2 to 10 in their old order");

        Check(KawaseBlurShader.FloatCount == 5 && KawaseBlurShader.RatioIndex == 2 && KawaseBlurShader.UpsampleIndex == 4,
            "the Kawase pass keeps size, ratio, upsample");
        Check(VariableBlurStageShader.FloatCount == 17 && VariableBlurStageShader.RampIndex == 2 && VariableBlurStageShader.SigmasIndex == 5
            && VariableBlurStageShader.IntervalIndex == 7 && VariableBlurStageShader.LowerRatioIndex == 9
            && VariableBlurStageShader.UpperRatioIndex == 11 && VariableBlurStageShader.LastIntervalIndex == 13
            && VariableBlurStageShader.FirstIntervalIndex == 14 && VariableBlurStageShader.LowerOffsetIndex == 15
            && VariableBlurStageShader.InputImageChild == 0 && VariableBlurStageShader.UpperImageChild == 1,
            "the stage pass keeps its seventeen floats and the lower image before the upper one");
    }

    private static void RenderingPasses()
    {
        using var input = Pattern(12, 6, (x, y) => new SKColor((byte)(20 * x), (byte)(40 * y), (byte)(255 - 20 * x)));
        byte[] Gaussian(SKImage source, double start, double end, double axisX, double axisY, double samples, double fast)
        {
            var fragment = FrameworkShaderLoader.LoadEmbeddedProgram(VariableBlurShader.FrameworkId).fragmentShader();
            VariableBlurShader.SetRamp(fragment, 1.0 / source.Width, 0, 0);
            VariableBlurShader.SetSigmas(fragment, start, end);
            VariableBlurShader.SetAxis(fragment, axisX, axisY);
            VariableBlurShader.SetSamples(fragment, samples);
            VariableBlurShader.SetFastKernel(fragment, fast);
            using var shader = DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), source,
                new SKSamplingOptions(SKFilterMode.Linear), NoImage, inputTileMode: SKShaderTileMode.Clamp);
            return Pixels(shader, source.Width, source.Height);
        }
        var original = Pixels(input);
        Check(Gaussian(input, 0, 0, 1, 0, 16, 0).AsSpan().SequenceEqual(original), "sigma 0 returns the input untouched");
        Check(Gaussian(input, 0, 0, 1, 0, 16, 1).AsSpan().SequenceEqual(original), "and so does the fast kernel at sigma 0");
        // Rows are constant along y, so a vertical blur of any strength changes nothing.
        using var rows = Pattern(12, 6, (x, _) => new SKColor((byte)(20 * x), 90, (byte)(255 - 20 * x)));
        foreach (var fast in new[] { 0.0, 1.0 })
            Check(MaxDifference(Gaussian(rows, 3, 3, 0, 1, 16, fast), Pixels(rows)) <= 1, $"a blur along an axis the image does not vary on keeps it (fast {fast})");
        // A horizontal blur of one bright column spreads it evenly to both sides and keeps its energy.
        using var column = Pattern(21, 3, (x, _) => x == 10 ? new SKColor(255, 255, 255) : new SKColor(0, 0, 0));
        foreach (var fast in new[] { 0.0, 1.0 })
        {
            var blurred = Gaussian(column, 2.5, 2.5, 1, 0, 16, fast);
            var total = 0;
            for (var x = 0; x < 21; x++)
            {
                total += blurred[(21 + x) * 4];
                Check(Math.Abs(blurred[(21 + x) * 4] - blurred[(21 + 20 - x) * 4]) <= 1, $"the kernel is symmetric (fast {fast})");
                if (x is > 0 and <= 10) Check(blurred[(21 + x) * 4] >= blurred[(21 + x - 1) * 4] - 1, $"and falls off from its centre (fast {fast})");
            }
            Check(blurred[(21 + 10) * 4] is > 20 and < 120 && Math.Abs(total - 255) <= 12, $"the column is spread, not lost: centre {blurred[(21 + 10) * 4]}, sum {total} (fast {fast})");
        }

        // Dual Kawase: both kernels' weights sum to one, at the real size ratio of an odd-sized input.
        using var flat = Pattern(9, 7, (_, _) => new SKColor(200, 80, 40));
        foreach (var (width, height, upsample) in new[] { (5, 4, false), (18, 14, true), (9, 7, false) })
        {
            var fragment = FrameworkShaderLoader.LoadEmbeddedProgram(KawaseBlurShader.FrameworkId).fragmentShader();
            KawaseBlurShader.SetRatio(fragment, 9.0 / width, 7.0 / height);
            KawaseBlurShader.SetUpsample(fragment, upsample ? 1 : 0);
            using var shader = DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), flat,
                new SKSamplingOptions(SKFilterMode.Linear), NoImage, inputTileMode: SKShaderTileMode.Clamp);
            var pixels = Pixels(shader, width, height);
            for (var index = 0; index < pixels.Length; index += 4)
                Check(Math.Abs(pixels[index] - 200) <= 1 && Math.Abs(pixels[index + 1] - 80) <= 1 && Math.Abs(pixels[index + 2] - 40) <= 1
                    && pixels[index + 3] == 255, $"a flat image stays flat through the Kawase {(upsample ? "up" : "down")} kernel");
        }

        // Stage blend: the lower child is input 0 and moves with lowerOffset; the upper child is input 1 and does not.
        using var lower = Pattern(8, 4, (x, _) => new SKColor((byte)(30 * x + 20), 0, 0));
        using var upper = Pattern(4, 2, (_, _) => new SKColor(0, 0, 240));
        byte[] Stage(double first, double last, double offsetX)
        {
            var fragment = FrameworkShaderLoader.LoadEmbeddedProgram(VariableBlurStageShader.FrameworkId).fragmentShader();
            // Sigma runs from 0 at the left edge to 8 at the right one.
            VariableBlurStageShader.SetRamp(fragment, 1.0 / 8, 0, 0);
            VariableBlurStageShader.SetSigmas(fragment, 0, 8);
            VariableBlurStageShader.SetInterval(fragment, 2, 6);
            VariableBlurStageShader.SetLowerRatio(fragment, 1, 1);
            VariableBlurStageShader.SetUpperRatio(fragment, .5, .5);
            VariableBlurStageShader.SetLastInterval(fragment, last);
            VariableBlurStageShader.SetFirstInterval(fragment, first);
            VariableBlurStageShader.SetLowerOffset(fragment, offsetX, 0);
            using var shader = DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), lower, Nearest, NoImage,
                inputTileMode: SKShaderTileMode.Clamp, additionalInputs: [upper]);
            return Pixels(shader, 8, 4);
        }
        foreach (var (first, last, offset) in new[] { (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (1.0, 1.0, -2.0) })
        {
            var pixels = Stage(first, last, offset);
            for (var x = 0; x < 8; x++)
            {
                var sigma = x + .5f;
                if ((first < .5 && sigma < 2) || (last < .5 && sigma >= 6))
                {
                    Near(pixels, 8, x, 1, 0, 0, 0, 0, $"outside the half-open band nothing is drawn ({first}, {last})");
                    continue;
                }
                var weight = Math.Clamp((sigma * sigma - 4) / (36 - 4), 0, 1);
                var from = Math.Clamp((int)MathF.Floor(x + .5f + (float)offset), 0, 7);
                Near(pixels, 8, x, 1, (30 * from + 20) / 255f * (1 - weight), 0, 240 / 255f * weight, 1,
                    $"variance interpolates the lower stage into the upper one ({first}, {last}, {offset})");
            }
        }
    }

    // StretchEffect and InkSparkle: the Flutter references, the float order and what the programs draw.
    private static void FlutterPortedEffects()
    {
        WidgetsShaderAssets.Register();
        MaterialShaderAssets.Register();
        var stretch = Descriptor("widgets.stretch-effect", typeof(WidgetsShaderAssets).Assembly, "Doroti.Framework.Widgets.Shaders.stretch_effect.sksl",
            "Doroti/src/Doroti.Framework.Widgets/Shaders/stretch_effect.wgsl", "image-filter",
            ("shaders/stretch_effect.frag", "packages/flutter/lib/src/widgets/shaders/stretch_effect.frag",
                "704a646ce01cebbc525fc4801c7fef3d4fc5c7ed36e3270c73b44ad5d8f0b204"),
            [("u_size", "float2"), ("u_max_stretch_intensity", "float"), ("u_overscroll_x", "float"), ("u_overscroll_y", "float"),
                ("u_interpolation_strength", "float")],
            ["u_texture"], ["android", "windows", "maccatalyst", "web"]);
        var sparkle = Descriptor("material.ink-sparkle", typeof(MaterialShaderAssets).Assembly, "Doroti.Material.Shaders.ink_sparkle.sksl",
            "packages/Doroti.Material/assets/shaders/ink_sparkle.wgsl", "paint",
            ("shaders/ink_sparkle.frag", "packages/flutter/lib/src/material/shaders/ink_sparkle.frag",
                "ed126d87b7df031187485bc37345a84aac211ee5efdeeb488ba28f6b0b817592"),
            [("u_color", "float4"), ("u_composite_1", "float4"), ("u_center", "float2"), ("u_max_radius", "float"),
                ("u_resolution_scale", "float2"), ("u_noise_scale", "float2"), ("u_noise_phase", "float"), ("u_circle1", "float2"),
                ("u_circle2", "float2"), ("u_circle3", "float2"), ("u_rotation1", "float2"), ("u_rotation2", "float2"), ("u_rotation3", "float2")],
            [], ["android", "windows", "maccatalyst", "web"]);
        Check(FloatCount(stretch) == 6 && FloatCount(sparkle) == 28, "the stretch filter takes 6 floats and the sparkle paint 28");

        // Floats 2 to 5 are intensity, x, y and interpolation; 0 and 1 are the input size.
        using var input = Pattern(16, 12, (x, y) => new SKColor((byte)(15 * x), (byte)(20 * y), 77));
        byte[] Stretch(double x, double y)
        {
            var fragment = FrameworkShaderLoader.LoadEmbeddedProgram("widgets.stretch-effect").fragmentShader();
            fragment.setFloat(2, 1);
            fragment.setFloat(3, x);
            fragment.setFloat(4, y);
            fragment.setFloat(5, .7);
            using var shader = DorotiSkiaRuntimeEffects.CreateImageFilterShader(Snapshot(fragment), input, Nearest, NoImage,
                inputTileMode: SKShaderTileMode.Clamp);
            return Pixels(shader, 16, 12);
        }
        var still = Pixels(input);
        Check(Stretch(0, 0).AsSpan().SequenceEqual(still), "no overscroll draws the child as it is");
        foreach (var (x, y) in new[] { (0.0, .5), (0.0, -.5), (.5, 0.0), (-.5, 0.0) })
        {
            var pixels = Stretch(x, y);
            Check(!pixels.AsSpan().SequenceEqual(still), $"overscroll ({x}, {y}) stretches the child");
            for (var row = 0; row < 12; row++)
            for (var column = 0; column < 16; column++)
            {
                var offset = (row * 16 + column) * 4;
                Check(pixels[offset + 3] == 255 && pixels[offset + 2] == 77, "a stretched pixel is still one of the child's own");
                // Only the overscrolled axis moves: the other channel is the untouched gradient.
                if (y != 0) Check(pixels[offset] == 15 * column, "a vertical stretch leaves each column where it was");
                else Check(pixels[offset + 1] == 20 * row, "a horizontal stretch leaves each row where it was");
            }
        }

        // The 28 floats in the order ink_sparkle.cs has always written them.
        byte[] Sparkle(double alpha, double sparkleAlpha, double radiusScale, double centerX, double centerY, double phase)
        {
            var fragment = FrameworkShaderLoader.LoadEmbeddedProgram("material.ink-sparkle").fragmentShader();
            double[] values =
            [
                .2, .4, .9, 1, alpha, sparkleAlpha, 1, radiusScale, centerX, centerY, 20, 1.0 / 64, 1.0 / 48, 2.1 / 64, 2.1 / 48, phase / 1000,
                .75 + phase * .01 * Math.Cos(.825), .75 + phase * .01 * Math.Sin(.825),
                .3 + phase * -.0066 * Math.Cos(.675), .3 + phase * -.0066 * Math.Sin(.675),
                1.5 + phase * -.0066 * Math.Cos(.525), 1.5 + phase * -.0066 * Math.Sin(.525),
                Math.Cos(1.7 * Math.PI), Math.Sin(1.7 * Math.PI), Math.Cos(2 * Math.PI), Math.Sin(2 * Math.PI),
                Math.Cos(2.75 * Math.PI), Math.Sin(2.75 * Math.PI),
            ];
            for (var index = 0; index < values.Length; index++) fragment.setFloat(index, values[index]);
            using var shader = DorotiSkiaRuntimeEffects.CreateShader(Snapshot(fragment), NoImage);
            // Drawn around the origin as the ink feature does, so negative coordinates are covered.
            return Pixels(shader, 64, 48, -32, -24);
        }
        // The wave alone: the colour at floats 0 to 3 times the alpha at float 4, inside the radius at float 10.
        var wave = Sparkle(.8, 0, 1, 0, 0, 3);
        Near(wave, 64, 32, 24, .2f * .8f, .4f * .8f, .9f * .8f, .8f, "the wave at its centre");
        Near(wave, 64, 0, 0, 0, 0, 0, 0, "the wave outside its radius");
        Near(wave, 64, 63, 47, 0, 0, 0, 0, "the wave outside its radius");
        Check(Sparkle(0, 0, 1, 0, 0, 3).All(value => value == 0), "no wave and no sparkle draw nothing");
        Check(CoveredPixels(Sparkle(.8, 0, .1, 0, 0, 3)) < CoveredPixels(wave) / 4, "a splash that has just started covers less than a grown one");
        var moved = Sparkle(.8, 0, 1, -10, -6, 3);
        Near(moved, 64, 22, 18, .2f * .8f, .4f * .8f, .9f * .8f, .8f, "the wave follows its centre into negative coordinates");
        // Sparkles ride the ring and change with the phase; they add to the wave, never take from it.
        var grown = Sparkle(.8, .6, 1, 0, 0, 3);
        Check(!grown.AsSpan().SequenceEqual(wave), "the sparkle alpha at float 5 adds sparkles");
        for (var index = 0; index < grown.Length; index++)
            Check(grown[index] >= wave[index] - 1, "a sparkle only brightens the wave");
        Near(grown, 64, 32, 24, .2f * .8f, .4f * .8f, .9f * .8f, .8f, "sparkles stay on the ring, away from the centre");
        Check(!Sparkle(.8, .6, 1, 0, 0, 40).AsSpan().SequenceEqual(grown), "the turbulence phase moves the sparkles");
        Check(Sparkle(.8, .6, 1, 0, 0, 3).AsSpan().SequenceEqual(grown), "the same floats draw the same pixels");
        // Negative coordinates: the noise cell is found with x - y * floor(x / y), so no quadrant is left bare.
        foreach (var (left, top) in new[] { (0, 0), (32, 0), (0, 24), (32, 24) })
        {
            var sparkles = 0;
            for (var y = top; y < top + 24; y++)
            for (var x = left; x < left + 32; x++)
                if (grown[(y * 64 + x) * 4 + 3] > wave[(y * 64 + x) * 4 + 3] + 1) sparkles++;
            Check(sparkles > 0, $"the quadrant at ({left - 32}, {top - 24}) has sparkles");
        }
    }

    private static void LoaderReadsBothDescriptorVersions()
    {
        FrameworkShaderLoader.RegisterResourceOwner(Tests);
        string[] targets = ["windows"];
        var owner = Tests.GetName().Name!;
        FrameworkShaderUniform[] uniforms = [new("uSize", "float2"), new("uPhase", "float")];
        FrameworkShaderAsset V1(string id, string sha) => new(id, null, null, null, "hand-written.sksl", sha, owner,
            AuroraShader.ResourceName, uniforms, [], "BSD-3-Clause", targets);
        FrameworkShaderAsset V2(string id, string packaged, int length, IReadOnlyList<FrameworkShaderUniform>? abi = null) =>
            new(id, null, null, null, "aurora.wgsl", AuroraShader.SourceSha256, owner, AuroraShader.ResourceName, abi ?? uniforms, [],
                "BSD-3-Clause", targets,
                new FrameworkShaderGeneration(AuroraShader.Compiler, AuroraShader.DefinitionSha256, packaged, length, AuroraShader.Usage));
        FrameworkShaderManifest.Register(Tests,
        [
            // v1: one hash, of the packaged bytes. v2: the WGSL hash, and the packaged one beside it.
            V1("tests.v1", AuroraShader.PackagedSha256),
            V1("tests.v1-drift", AuroraShader.SourceSha256),
            V2("tests.v2", AuroraShader.PackagedSha256, AuroraShader.PackagedLength),
            V2("tests.v2-hash", AuroraShader.SourceSha256, AuroraShader.PackagedLength),
            V2("tests.v2-length", AuroraShader.PackagedSha256, AuroraShader.PackagedLength + 1),
            V2("tests.v2-abi", AuroraShader.PackagedSha256, AuroraShader.PackagedLength, [new("uSize", "float2"), new("uPhase", "float2")]),
        ]);
        Check(FrameworkShaderManifest.Get("tests.v1").SchemaVersion == FrameworkShaderManifest.HandWrittenSchemaVersion
            && FrameworkShaderManifest.Get("tests.v2").SchemaVersion == FrameworkShaderManifest.SchemaVersion
            && FrameworkShaderManifest.Get("tests.v1").PackagedSha256 == AuroraShader.PackagedSha256
            && FrameworkShaderManifest.Get("tests.v2").AdaptedSourceSha256 == AuroraShader.SourceSha256
            && AuroraShader.SourceSha256 != AuroraShader.PackagedSha256, "the two descriptor versions are told apart and keep their hashes apart");
        Check(FrameworkShaderLoader.LoadEmbeddedProgram("tests.v1").debugName == "tests.v1", "a hand-written descriptor still loads");
        Check(FrameworkShaderLoader.LoadEmbeddedProgram("tests.v2").abi is not null, "a generated descriptor loads with its ABI attached");
        foreach (var (id, text) in new[]
        {
            ("tests.v1-drift", "packaged hash mismatch"), ("tests.v2-hash", "packaged hash mismatch"),
            ("tests.v2-length", "packaged length mismatch"), ("tests.v2-abi", "ABI drifted"),
        })
        {
            var error = Throws<InvalidDataException>(() => FrameworkShaderLoader.LoadEmbeddedProgram(id), $"{id} is refused");
            Check(error.Message.Contains(text, StringComparison.Ordinal), $"{id} says why: {error.Message}");
        }
        // Registering again with another hash, owner or ABI is refused; the same descriptor is not.
        FrameworkShaderManifest.Register(Tests, [V2("tests.v2", AuroraShader.PackagedSha256, AuroraShader.PackagedLength)]);
        Throws<InvalidOperationException>(() => FrameworkShaderManifest.Register(Tests,
            [V2("tests.v2", AuroraShader.DefinitionSha256, AuroraShader.PackagedLength)]), "another packaged hash under the same id is refused");
        Throws<InvalidOperationException>(() => FrameworkShaderManifest.Register(Tests, [V1("rendering.kawase-blur", AuroraShader.PackagedSha256)]),
            "another owner's id is refused");
        Throws<ArgumentException>(() => FrameworkShaderManifest.Register(Tests,
            [V2("tests.v2-bad", "not-a-hash", AuroraShader.PackagedLength)]), "a generated descriptor needs a packaged SHA-256");
    }

    private static FrameworkShaderAsset Descriptor(string id, Assembly owner, string resource, string source, string usage,
        (string Key, string Path, string Sha)? flutter, (string Name, string Type)[] uniforms, string[] children, string[] targets)
    {
        var asset = FrameworkShaderManifest.Get(id);
        var generation = asset.Generation ?? throw new InvalidOperationException($"{id} is not a generated descriptor");
        Check(asset.SchemaVersion == FrameworkShaderManifest.SchemaVersion && asset.OwningAssembly == owner.GetName().Name
            && asset.EmbeddedResourceName == resource && asset.AdaptedSourcePath == source && asset.License == "BSD-3-Clause"
            && generation.Usage == usage && generation.Compiler.StartsWith("doroti-wgsl/", StringComparison.Ordinal),
            $"{id} keeps its owner, resource name and licence, and names its WGSL source");
        Check(asset.FlutterAssetKey == flutter?.Key && asset.FlutterSourcePath == flutter?.Path && asset.FlutterSourceSha256 == flutter?.Sha,
            $"{id} keeps its Flutter reference");
        Check(asset.Uniforms.Select(uniform => (uniform.Name, uniform.Type)).SequenceEqual(uniforms)
            && asset.Samplers.Select(sampler => sampler.Name).SequenceEqual(children)
            && asset.Samplers.Select(sampler => sampler.Index).SequenceEqual(Enumerable.Range(0, children.Length))
            && asset.TargetSupport.SequenceEqual(targets), $"{id} keeps its uniforms, children and targets");
        using var stream = owner.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"{resource} is not embedded");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        var bytes = buffer.ToArray();
        Check(Sha(bytes) == generation.PackagedSha256 && bytes.Length == generation.PackagedLength && asset.PackagedSha256 == generation.PackagedSha256
            && asset.AdaptedSourceSha256 != generation.PackagedSha256, $"{id} states the hash of the packaged bytes apart from its source's");
        // The repository's WGSL is what the descriptor's source hash was taken from.
        if (RepositoryRoot() is { } root)
            Check(File.Exists(System.IO.Path.Combine(root, source)), $"{source} is in the repository");
        var program = FrameworkShaderLoader.LoadEmbeddedProgram(id);
        DorotiSkiaRuntimeEffects.Validate(program.source, id);
        return asset;
    }

    private static int FloatCount(FrameworkShaderAsset asset) =>
        asset.Uniforms.Sum(uniform => uniform.Type switch { "float" => 1, "float2" => 2, "float3" => 3, "float4" => 4, _ => throw new InvalidOperationException(uniform.Type) });

    private static string? RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "tools", "Doroti.Wgsl", "Cargo.toml"))) return directory.FullName;
        return null;
    }

    private static byte[] Resource(string name)
    {
        using var stream = Tests.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is not embedded");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Text(string resource) => Encoding.UTF8.GetString(Resource(resource));

    private static FragmentProgram Program(string resource) => FragmentProgram.fromSource(Text(resource), resource);

    private static FragmentShaderSnapshot Snapshot(FragmentShader fragment) => (FragmentShaderSnapshot)ShaderSnapshot.Capture(fragment);

    private static double[] Floats(FragmentShader fragment) => [.. fragment.CaptureState().Floats];

    private static SKShader NoImage(Doroti.Ui.Image image) => throw new InvalidOperationException("No image sampler is bound in these cases.");

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static SKImage Pattern(int width, int height, Func<int, int, SKColor> color)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            bitmap.SetPixel(x, y, color(x, y));
        return SKImage.FromBitmap(bitmap);
    }

    private static byte[] Pixels(SKShader shader, int width, int height, float originX = 0, float originY = 0)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(-originX, -originY);
        using var paint = new SKPaint { Shader = shader, BlendMode = SKBlendMode.Src };
        canvas.DrawRect(new SKRect(originX, originY, originX + width, originY + height), paint);
        canvas.Flush();
        return bitmap.GetPixelSpan().ToArray();
    }

    private static byte[] Pixels(SKImage image)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        Check(image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0), "the image can be read back");
        return bitmap.GetPixelSpan().ToArray();
    }

    // Premultiplied RGBA8888, each channel within one step of the expected value.
    private static void Near(byte[] pixels, int width, int x, int y, float r, float g, float b, float a, string what)
    {
        var offset = (y * width + x) * 4;
        float[] expected = [r, g, b, a];
        for (var channel = 0; channel < 4; channel++)
            if (Math.Abs(pixels[offset + channel] - expected[channel] * 255) > 1.01f)
                throw new InvalidOperationException(
                    $"{what}: pixel ({x}, {y}) is ({pixels[offset]}, {pixels[offset + 1]}, {pixels[offset + 2]}, {pixels[offset + 3]}), "
                    + $"expected ({r * 255:0.#}, {g * 255:0.#}, {b * 255:0.#}, {a * 255:0.#})");
    }

    private static int MaxDifference(byte[] left, byte[] right)
    {
        var max = 0;
        for (var index = 0; index < left.Length; index++) max = Math.Max(max, Math.Abs(left[index] - right[index]));
        return max;
    }

    private static int CoveredPixels(byte[] pixels)
    {
        var count = 0;
        for (var index = 3; index < pixels.Length; index += 4) if (pixels[index] != 0) count++;
        return count;
    }

    private static TException Throws<TException>(Action action, string what) where TException : Exception
    {
        try { action(); }
        catch (TargetInvocationException error) when (error.InnerException is TException inner) { return inner; }
        catch (TException error) { return error; }
        throw new InvalidOperationException($"Expected {typeof(TException).Name}: {what}");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    /// <summary>An application assembly reduced to the two resources the shader list is about.</summary>
    private sealed class ListedAssembly(string list, byte[] program) : Assembly
    {
        public override Stream? GetManifestResourceStream(string name) => name switch
        {
            DorotiGeneratedShaderAssets.ResourceName => new MemoryStream(Encoding.UTF8.GetBytes(list)),
            "aurora" => new MemoryStream(program),
            _ => null,
        };
    }
}
