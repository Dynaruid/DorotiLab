using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Doroti.Framework.Gestures;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Hosting;
using Doroti.Skia.Rendering;
using Doroti.Ui;
using SkiaSharp;
using Size = Doroti.Ui.Size;

// Headless frame benchmark. It runs an application's real widget tree with
// the production SkiaSceneRenderer on a CPU surface, feeds input on a virtual
// 60 Hz clock, and reports the framework (build, layout, paint, scene) and
// raster cost of each frame with the managed bytes allocated on this thread.
//
//   dotnet run -c Release -- <gem-drag|gem-turn|testbed-scroll> [--frames N] [--json path] [--repeat N]

// Phase times come from the view's frame trace, read once after a run.
Environment.SetEnvironmentVariable("DOROTI_FRAME_TRACE_CAPACITY", "65536");
// Windows may run a process started in the background at reduced clock speed
// (EcoQoS), which made back-to-back runs of one build differ by 2.5x.
PowerThrottling.OptOut();
var scenario = args.Length > 0 ? args[0] : "gem-drag";
var frames = ReadInt("--frames", 240);
var repeat = ReadInt("--repeat", 1);
var jsonPath = ReadString("--json");
var noRaster = args.Contains("--no-raster");
Bench.PngPath = ReadString("--png");

var results = new List<BenchResult>();
for (var run = 0; run < repeat; run++)
{
    var result = Bench.Run(scenario, frames, raster: !noRaster);
    results.Add(result);
    result.Print(run);
    foreach (var (k, v) in Bench.Dispositions) Console.WriteLine($"  paint {k}: {v}");
    Bench.Dispositions.Clear();
}
if (jsonPath is not null)
    File.WriteAllText(jsonPath, JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));

int ReadInt(string name, int fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1]) : fallback;
}
string? ReadString(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

internal sealed record FrameSample(double UiMs, double RasterMs, long UiBytes, long RasterBytes,
    double BuildMs, double LayoutMs, double PaintMs, double SceneMs, double FinalizeMs);

internal sealed record BenchResult(string Scenario, int Frames, double UiMedian, double UiP90, double UiMax,
    double RasterMedian, double RasterP90, double BuildMedian, double LayoutMedian, double PaintMedian,
    double SceneMedian, double FinalizeMedian, long UiBytesMedian, long RasterBytesMedian, int Gen0, int Gen1, int Gen2,
    double TotalUiMs, double TotalRasterMs)
{
    public void Print(int run) => Console.WriteLine(
        $"{Scenario} run {run}: frames {Frames}  ui median {UiMedian:F3} p90 {UiP90:F3} max {UiMax:F3} ms" +
        $"  [build {BuildMedian:F3} layout {LayoutMedian:F3} paint {PaintMedian:F3} scene {SceneMedian:F3} finalize {FinalizeMedian:F3}]" +
        $"  raster median {RasterMedian:F3} p90 {RasterP90:F3} ms  alloc ui {UiBytesMedian} raster {RasterBytesMedian} B/frame" +
        $"  gc {Gen0}/{Gen1}/{Gen2}  total ui {TotalUiMs:F1} raster {TotalRasterMs:F1} ms");
}

internal static class Bench
{
    private const double Width = 1080, Height = 760;
    internal static readonly Dictionary<string, int> Dispositions = [];
    internal static string? PngPath;

    internal static BenchResult Run(string scenario, int frames, bool raster)
    {
        var context = new BenchSynchronizationContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            return RunCore(scenario, frames, raster, context);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static BenchResult RunCore(string scenario, int frameCount, bool raster, BenchSynchronizationContext context)
    {
        var descriptor = scenario.StartsWith("gem", StringComparison.Ordinal)
            ? DorotiApplicationFactory.Create<DorotiGemApp.Program>(DorotiLaunchContext.Create("bench", "win-x64"))
            : DorotiApplicationFactory.Create<DorotiTestbedApp.Program>(DorotiLaunchContext.Create("bench", "win-x64"));
        var dispatcher = new BenchDispatcher(context);
        using var session = new DorotiHostSession(descriptor.EntrypointFactory(), applicationDispatcher: dispatcher);
        var host = new BenchHost(1, Width, Height, 1.25);
        var background = descriptor.ViewConfiguration.backgroundColor;
        using var renderer = new SkiaSceneRenderer(1, host, background, background, "bench/cpu",
            Doroti.Skia.RuntimeEffects.DorotiSkiaRuntimeEffects.ValidationBackend, "bench/cpu");
        Doroti.Skia.Fonts.NativeDefaultFonts.Register(renderer);
        var capabilities = new DorotiViewCapabilities("bench/cpu")
            .Register<IViewHostCapability>(DorotiCapabilityIds.ViewLifecycleMetrics, host)
            .Register<IFrameHostCapability>(DorotiCapabilityIds.ViewFrameDispatch, host)
            .Register<IInputHostCapability>(DorotiCapabilityIds.InputEvents, host)
            .Register<IPlatformEnvironmentHostCapability>(DorotiCapabilityIds.PlatformEnvironment, host)
            .Register<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene, renderer)
            .Register<IParagraphHostCapability>(DorotiCapabilityIds.GraphicsText, renderer)
            .Register<IFontHostCapability>(DorotiCapabilityIds.GraphicsFont, renderer)
            .Register<ITextureHostCapability>(DorotiCapabilityIds.GraphicsTexture, renderer)
            .Register<IImageHostCapability>(DorotiCapabilityIds.GraphicsImage, renderer)
            .Register<IPlatformMessageHostCapability>(DorotiCapabilityIds.PlatformMessaging, host)
            .Register<IPlatformServicesHostCapability>(DorotiCapabilityIds.PlatformServices, host);
        // Like the native hosts, bootstrap the framework when the view attaches.
        session.Start(deferFrameworkBootstrap: true);
        DorotiView view;
        using (session.dispatcher.EnterScope())
        {
            view = session.dispatcher.RegisterView(1, capabilities);
            renderer.AttachFrameworkTrace(view.FrameTrace);
            session.AttachView(view);
            renderer.AttachSurface(host.RequestInvalidate);
            view.ScheduleFrame(DorotiUiInvocation.Managed("bench initial scene"));
        }
        view.FrameTrace.MeasureRecordingTime = true;
        var physicalWidth = (int)Math.Round(Width * host.Scale);
        var physicalHeight = (int)Math.Round(Height * host.Scale);
        using var surface = SKSurface.Create(new SKImageInfo(physicalWidth, physicalHeight, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("No raster surface.");
        var clock = TimeSpan.Zero;
        var frame = TimeSpan.FromTicks(166_667);

        // One frame: drain posted work, deliver this frame's input, run the
        // framework frame and raster whatever it submitted.
        FrameSample? Pump(Action? input)
        {
            context.Drain();
            if (input is not null)
            {
                input();
                context.Drain();
            }
            FrameSample? sample = null;
            if (host.TakeFrame() is { } callback)
            {
                var bytes = GC.GetAllocatedBytesForCurrentThread();
                var started = Stopwatch.GetTimestamp();
                callback(clock);
                var ui = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                var uiBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                context.Drain();
                double rasterMs = 0;
                long rasterBytes = 0;
                if (raster && host.TakeInvalidate())
                {
                    bytes = GC.GetAllocatedBytesForCurrentThread();
                    started = Stopwatch.GetTimestamp();
                    var painted = renderer.Paint(surface, physicalWidth, physicalHeight, host.ResizeTarget);
                    Dispositions[painted.Disposition.ToString() + "/" + (painted.MatchResult?.ToString() ?? "")] =
                        Dispositions.GetValueOrDefault(painted.Disposition.ToString() + "/" + (painted.MatchResult?.ToString() ?? "")) + 1;
                    surface.Flush();
                    if (painted.Completion is { } completion) renderer.CompletePaint(completion);
                    rasterMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    rasterBytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
                }
                sample = new(ui, rasterMs, uiBytes, rasterBytes, 0, 0, 0, 0, 0);
            }
            clock += frame;
            return sample;
        }

        // Start up and settle: fonts load asynchronously, Gem probes its effect.
        for (var i = 0; i < 600; i++)
        {
            Pump(null);
            if (i > 120 && !host.HasFrame && context.IsEmpty) break;
            if (!host.HasFrame) Thread.Sleep(1);
        }
        for (var i = 0; i < 30; i++) Pump(null);

        var samples = new List<FrameSample>();
        var inputs = Scenario(scenario, host, session.dispatcher, view, frameCount, () => clock);
        var gc0 = GC.CollectionCount(0);
        var gc1 = GC.CollectionCount(1);
        var gc2 = GC.CollectionCount(2);
        foreach (var input in inputs)
        {
            if (Pump(input) is { } sample) samples.Add(sample);
        }
        // Let animations run out.
        for (var i = 0; i < 600 && host.HasFrame; i++)
        {
            if (Pump(null) is { } sample) samples.Add(sample);
        }
        samples = WithPhases(view.FrameTrace.Snapshot(), samples);
        if (PngPath is not null && raster)
        {
            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var file = File.Create(PngPath);
            data.SaveTo(file);
        }
        var result = Summarize(scenario, samples, GC.CollectionCount(0) - gc0, GC.CollectionCount(1) - gc1,
            GC.CollectionCount(2) - gc2);
        using (session.dispatcher.EnterScope())
        {
            session.DetachView(view);
            view.Dispose();
        }
        return result;
    }

    private static IEnumerable<Action?> Scenario(string scenario, BenchHost host, PlatformDispatcher dispatcher, DorotiView view,
        int frames, Func<TimeSpan> clock)
    {
        switch (scenario)
        {
            case "gem-drag":
            {
                Offset? found;
                using (dispatcher.EnterScope())
                using (view.EnterInvocationScope())
                    found = FindStone();
                var start = found ?? throw new InvalidOperationException("The stone was not found.");
                yield return () => host.Pointer(clock(), PointerChange.add, start, 0);
                yield return () => host.Pointer(clock(), PointerChange.down, start, 1);
                for (var i = 1; i <= frames; i++)
                {
                    var t = i / (double)frames * Math.PI * 4;
                    var at = new Offset(start.dx + Math.Sin(t) * 140, start.dy + (1 - Math.Cos(t)) * 50);
                    yield return () => host.Pointer(clock(), PointerChange.move, at, 1);
                }
                yield return () => host.Pointer(clock(), PointerChange.up, start, 0);
                break;
            }
            case "gem-turn":
            {
                // Page Down, then Page Up, each followed by its animation.
                for (var turn = 0; turn < 4; turn++)
                {
                    var down = turn % 2 == 0;
                    yield return () => host.Key(clock(), KeyEventType.down, down ? 0x0007004e : 0x0007004b,
                        down ? 0x00100000307 : 0x00100000308);
                    yield return () => host.Key(clock(), KeyEventType.up, down ? 0x0007004e : 0x0007004b,
                        down ? 0x00100000307 : 0x00100000308);
                    for (var i = 0; i < frames / 4; i++) yield return null;
                }
                break;
            }
            case "testbed-scroll":
            {
                var at = new Offset(Width / 2, Height / 2);
                yield return () => host.Pointer(clock(), PointerChange.add, at, 0, PointerDeviceKind.mouse);
                for (var i = 0; i < frames; i++)
                {
                    var delta = (i / 60) % 2 == 0 ? 30.0 : -30.0;
                    yield return () => host.Scroll(clock(), at, delta);
                }
                break;
            }
            case "testbed-drag":
            {
                var at = new Offset(Width / 2, Height * 0.75);
                yield return () => host.Pointer(clock(), PointerChange.add, at, 0, PointerDeviceKind.touch);
                yield return () => host.Pointer(clock(), PointerChange.down, at, 1, PointerDeviceKind.touch);
                for (var i = 1; i <= frames; i++)
                {
                    var y = at.dy - Math.Sin(i / (double)frames * Math.PI * 2) * 300;
                    var p = new Offset(at.dx, y);
                    yield return () => host.Pointer(clock(), PointerChange.move, p, 1, PointerDeviceKind.touch);
                }
                yield return () => host.Pointer(clock(), PointerChange.up, at, 0, PointerDeviceKind.touch);
                break;
            }
            default:
                throw new ArgumentException($"Unknown scenario {scenario}.");
        }
    }

    private static Offset? FindStone()
    {
        var binding = RendererBinding.instance;
        for (var y = 40.0; y < Height - 40; y += 8)
        for (var x = 40.0; x < Width - 40; x += 8)
        {
            var result = new HitTestResult();
            binding.hitTestInView(result, new Offset(x, y), 1);
            foreach (var entry in result.path)
            {
                if (entry.target is RenderCustomPaint { painter: { } painter } && painter.GetType().Name == "GemOutline")
                {
                    // Aim at the middle of the stone, not its rim.
                    return new Offset(x + 12, y + 12);
                }
            }
        }
        return null;
    }

    // The last frames in the trace are the measured ones, one beginFrame each.
    private static List<FrameSample> WithPhases(IReadOnlyList<DorotiFrameTraceEntry> trace, List<FrameSample> samples)
    {
        var begins = new List<int>();
        for (var i = 0; i < trace.Count; i++)
            if (trace[i].Phase == DorotiFramePhase.beginFrame) begins.Add(i);
        if (begins.Count < samples.Count) return samples;
        var first = begins.Count - samples.Count;
        var result = new List<FrameSample>(samples.Count);
        for (var k = 0; k < samples.Count; k++)
        {
            var from = begins[first + k];
            var to = first + k + 1 < begins.Count ? begins[first + k + 1] : trace.Count;
            long At(DorotiFramePhase phase)
            {
                for (var i = from; i < to; i++)
                    if (trace[i].Phase == phase) return trace[i].RecordedAtMicroseconds;
                return 0;
            }
            double Span(DorotiFramePhase a, DorotiFramePhase b)
            {
                var x = At(a);
                var y = At(b);
                return x == 0 || y == 0 ? 0 : (y - x) / 1000.0;
            }
            var sceneEnd = At(DorotiFramePhase.semanticsBuild) != 0 ? DorotiFramePhase.semanticsBuild : DorotiFramePhase.finalizeTree;
            result.Add(samples[k] with
            {
                BuildMs = Span(DorotiFramePhase.build, DorotiFramePhase.layout),
                LayoutMs = Span(DorotiFramePhase.layout, DorotiFramePhase.paint),
                PaintMs = Span(DorotiFramePhase.paint, DorotiFramePhase.sceneBuild),
                SceneMs = Span(DorotiFramePhase.sceneBuild, sceneEnd),
                FinalizeMs = Span(DorotiFramePhase.finalizeTree, DorotiFramePhase.finalizeTreeEnd),
            });
        }
        return result;
    }

    private static BenchResult Summarize(string scenario, List<FrameSample> samples, int gen0, int gen1, int gen2)
    {
        static double Q(IEnumerable<double> values, double q)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)Math.Floor(q * sorted.Length))];
        }
        static long QL(IEnumerable<long> values, double q)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)Math.Floor(q * sorted.Length))];
        }
        return new(scenario, samples.Count,
            Q(samples.Select(s => s.UiMs), .5), Q(samples.Select(s => s.UiMs), .9), samples.Count == 0 ? 0 : samples.Max(s => s.UiMs),
            Q(samples.Select(s => s.RasterMs), .5), Q(samples.Select(s => s.RasterMs), .9),
            Q(samples.Select(s => s.BuildMs), .5), Q(samples.Select(s => s.LayoutMs), .5), Q(samples.Select(s => s.PaintMs), .5),
            Q(samples.Select(s => s.SceneMs), .5), Q(samples.Select(s => s.FinalizeMs), .5),
            QL(samples.Select(s => s.UiBytes), .5), QL(samples.Select(s => s.RasterBytes), .5), gen0, gen1, gen2,
            samples.Sum(s => s.UiMs), samples.Sum(s => s.RasterMs));
    }
}

internal sealed class BenchSynchronizationContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback, object?)> _queue = new();
    public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));
    public override void Send(SendOrPostCallback d, object? state) => d(state);
    public override SynchronizationContext CreateCopy() => this;
    public bool IsEmpty => _queue.IsEmpty;

    public void Drain()
    {
        for (var i = 0; i < 10_000 && _queue.TryDequeue(out var work); i++) work.Item1(work.Item2);
    }
}

internal sealed class BenchDispatcher(BenchSynchronizationContext context) : IDorotiApplicationDispatcher
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    public bool HasThreadAccess => Environment.CurrentManagedThreadId == _thread;

    public ValueTask InvokeAsync(Action callback, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (HasThreadAccess)
        {
            callback();
            return ValueTask.CompletedTask;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Post(_ =>
        {
            try
            {
                callback();
                completion.TrySetResult();
            }
            catch (Exception error) { completion.TrySetException(error); }
        }, null);
        return new(completion.Task);
    }

    public async ValueTask<T> InvokeAsync<T>(Func<T> callback, CancellationToken cancellationToken = default)
    {
        T result = default!;
        await InvokeAsync(() => { result = callback(); }, cancellationToken);
        return result;
    }
}

internal sealed class BenchHost : IViewHostCapability, IFrameHostCapability, IInputHostCapability,
    IPlatformEnvironmentHostCapability, ISkiaSceneRendererHost, IPlatformMessageHostCapability, IViewFocusRequestCapability, IPlatformServicesHostCapability
{
    private readonly ulong _viewId;
    private readonly double _width, _height;
    private Action<TimeSpan>? _frame;
    private bool _invalidated;
    private long _input;

    public BenchHost(ulong viewId, double width, double height, double scale)
    {
        _viewId = viewId;
        _width = width;
        _height = height;
        Scale = scale;
        Metrics = new(new Size(width * scale, height * scale), scale, ViewPadding.zero, ViewPadding.zero,
            ViewPadding.zero, AppLifecycleState.resumed, 1, 1);
        Configuration = new([], Brightness.light, false, false, HostOperatingSystem.windows);
    }

    public double Scale { get; }
    public ViewMetrics Metrics { get; }
    public PlatformConfiguration Configuration { get; }
    public long InputSequence => _input;
    public long SurfaceGeneration => Metrics.surfaceGeneration;
    public DorotiResizeEpoch ResizeTarget => new(1, _width, _height, (int)Math.Round(_width * Scale),
        (int)Math.Round(_height * Scale), Scale, Scale, 0);
    public DorotiViewEpoch ViewEpoch => new(_viewId, 1, Metrics.generation, _width, _height,
        (int)Math.Round(_width * Scale), (int)Math.Round(_height * Scale), Scale, Scale, 0);

    public event Action<ViewMetrics>? MetricsChanged { add { } remove { } }
    public event Action<AppLifecycleState>? LifecycleChanged { add { } remove { } }
    public event Action? CloseRequested { add { } remove { } }
    public event Action? Closed { add { } remove { } }
    public event Action<PlatformConfiguration>? ConfigurationChanged { add { } remove { } }
    public event Action<PointerDataPacket>? PointerData;
    public event Action<KeyData>? KeyData;
    public event Action<RawFocusData>? FocusData { add { } remove { } }
    public event Action<int, SemanticsAction, object?>? SemanticsAction { add { } remove { } }
    public event Action<long, TimeSpan>? InputReceived;

    public bool HasFrame => _frame is not null;
    public void ScheduleFrame(Action<TimeSpan> callback) => _frame = callback;
    public Action<TimeSpan>? TakeFrame()
    {
        var frame = _frame;
        _frame = null;
        return frame;
    }
    public bool TakeInvalidate()
    {
        var value = _invalidated;
        _invalidated = false;
        return value;
    }
    public void RequestInvalidate() => _invalidated = true;
    public ValueTask<ReadOnlyMemory<byte>?> SendAsync(string channel, ReadOnlyMemory<byte>? data,
        CancellationToken cancellationToken = default) => ValueTask.FromResult<ReadOnlyMemory<byte>?>(null);
    public void SetMessageHandler(string channel, PlatformMessageHandler? handler) { }
    public void RequestFocus(ViewFocusState state, ViewFocusDirection direction) { }
    public ValueTask<string?> GetClipboardTextAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<string?>(null);
    public ValueTask SetClipboardTextAsync(string text, CancellationToken cancellationToken = default) =>
        ValueTask.CompletedTask;
    public void SetCursor(DorotiMouseCursorKind cursor) { }
    public void UpdateSemantics(SemanticsUpdate update) { }
    public void ClearSemantics() { }
    public void Show() { }
    public void Resize(Size logicalSize) { }
    public void Close() { }
    public void Dispose() { }

    public void Pointer(TimeSpan time, PointerChange change, Offset at, long buttons,
        PointerDeviceKind kind = PointerDeviceKind.mouse)
    {
        _input++;
        InputReceived?.Invoke(_input, time);
        PointerData?.Invoke(new PointerDataPacket([new(_viewId, time, change, kind, 1, at.dx * Scale, at.dy * Scale,
            0, 0, buttons, pointerIdentifier: 1)]));
    }

    public void Scroll(TimeSpan time, Offset at, double deltaY)
    {
        _input++;
        InputReceived?.Invoke(_input, time);
        PointerData?.Invoke(new PointerDataPacket([new(_viewId, time, PointerChange.hover, PointerDeviceKind.mouse, 1,
            at.dx * Scale, at.dy * Scale, 0, 0, 0, scrollDeltaY: deltaY * Scale, signalKind: PointerSignalKind.scroll)]));
    }

    public void Key(TimeSpan time, KeyEventType type, long physical, long logical)
    {
        _input++;
        InputReceived?.Invoke(_input, time);
        KeyData?.Invoke(new(_viewId, time, type, physical, logical, false));
    }
}

internal static partial class PowerThrottling
{
    private const int ProcessPowerThrottling = 4;
    private const uint ExecutionSpeed = 0x1;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct State
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(nint process, int informationClass, ref State information, uint size);

    internal static void OptOut()
    {
        if (!OperatingSystem.IsWindows()) return;
        // Control the execution-speed policy and leave it off: always full speed.
        var state = new State { Version = 1, ControlMask = ExecutionSpeed, StateMask = 0 };
        var applied = SetProcessInformation(Process.GetCurrentProcess().Handle, ProcessPowerThrottling, ref state,
            (uint)System.Runtime.InteropServices.Marshal.SizeOf<State>());
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High; } catch (System.ComponentModel.Win32Exception) { }
        if (!applied) Console.Error.WriteLine("power throttling opt-out failed: " + System.Runtime.InteropServices.Marshal.GetLastPInvokeError());
    }
}
