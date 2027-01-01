using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using Doroti.Hosting;
using Doroti.Skia.Rendering;
using Doroti.Ui;
using SkiaSharp;

namespace Doroti.Host.Web;

/// <summary>One coordinator per browser owner; DOM operations use the existing Worker control mailbox.</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserPlatformViewHost : IPlatformViewDispatcher, IDisposable
{
    private static readonly Dictionary<int, BrowserPlatformViewHost> Hosts = [];
    private static readonly List<Task> Retirements = [];
    private readonly int _hostId;
    private readonly PlatformEffectSupport _effects;
    private readonly SynchronizationContext _context =
        SynchronizationContext.Current
        ?? throw new InvalidOperationException(
            "Browser platform views require the JS owner context."
        );
    private readonly Dictionary<PlatformViewHandle, Instance> _instances = [];
    private PlatformCompositionPlan? _pending;
    private bool _closed;
    private long _frame;
    private bool _composed;
    private bool _nextComposed;
    private readonly string? _rasterBenchmark = Environment.GetEnvironmentVariable("DOROTI_WEB_RASTER_BENCHMARK");

    // Reserve stable DOM paint-order slots for independently retained pictures.
    // Larger/unsupported groups keep the existing single-raster fallback.
    private const int RasterSlots = 8;
    private const long RasterByteBudget = 64 * 1024 * 1024;

    private sealed record CachedRaster(
        SkiaPlatformRasterContent.CacheScope Scope,
        SkiaPlatformRasterContent.Slice Slice
    );

    private Dictionary<int, CachedRaster> _rasters = [],
        _nextRasters = [];
    internal static IEnumerable<IPlatformViewFactory> Factories => [new Factory(null)];
    internal PlatformViewCoordinator Coordinator { get; }
    internal static readonly PlatformEffectSupport Effects = new(
        true,
        4,
        16,
        Saturation: true,
        Reason: "Browser CSS isotropic backdrop sigma 0–16; actual sampling depends on browser and embedding policy."
    );

    internal BrowserPlatformViewHost(ulong owner, int hostId, bool enabled, bool backdrop)
    {
        _hostId = hostId;
        _effects = backdrop ? Effects : PlatformEffectSupport.Unsupported;
        Coordinator = new(owner, "browser/dom", new(enabled ? [new Factory(this)] : []), this);
        Hosts.Add(hostId, this);
    }

    internal static void Dispatch(int hostId, string json)
    {
        if (!Hosts.TryGetValue(hostId, out var host) || host._closed)
        {
            return;
        }

        using var document = JsonDocument.Parse(json);
        var e = document.RootElement;
        var identity = e.GetProperty("identity");
        var handle = new PlatformViewHandle(
            ulong.Parse(identity.GetProperty("owner").GetString()!),
            long.Parse(identity.GetProperty("id").GetString()!),
            long.Parse(identity.GetProperty("generation").GetString()!)
        );
        if (!host._instances.TryGetValue(handle, out var instance))
        {
            return;
        }

        if (e.TryGetProperty("focused", out _))
        {
            instance.Focused(handle);
            return;
        }
        instance.Notify(
            new(
                handle,
                e.GetProperty("NavigationId").GetInt64(),
                e.GetProperty("DocumentGeneration").GetInt64(),
                (WebViewEventKind)e.GetProperty("Kind").GetInt32(),
                Text("Url"),
                Text("Error"),
                Text("MessageName"),
                Text("MessageJson"),
                e.TryGetProperty("MessageRequestId", out var id) ? id.GetInt64() : 0
            )
            {
                NavigationRequestId = e.TryGetProperty("NavigationRequestId", out var navigationRequest)
                    ? navigationRequest.GetInt64() : 0,
                FailureCode = e.TryGetProperty("FailureCode", out var code) ? (WebViewError)code.GetInt32() : null,
                DocumentReady = e.TryGetProperty("DocumentReady", out var ready) ? ready.GetBoolean() : null,
            }
        );
        string? Text(string key) =>
            e.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
    }

    public ValueTask InvokeAsync(Func<ValueTask> action)
    {
        if (SynchronizationContext.Current == _context)
        {
            return action();
        }

        var completion = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        _context.Post(
            async _ =>
            {
                try
                {
                    await action();
                    completion.SetResult();
                }
                catch (Exception error)
                {
                    completion.SetException(error);
                }
            },
            null
        );
        return new(completion.Task);
    }

    // One request to the DOM owner: the action, the view it addresses, then the action's own members.
    internal static string RequestJson<TState>(
        string action,
        PlatformViewHandle handle,
        TState state,
        Action<Utf8JsonWriter, TState> writeMembers
    ) =>
        BrowserJson.Text(
            (action, handle, state, writeMembers),
            static (writer, request) =>
            {
                writer.WriteStartObject();
                writer.WriteString("action", request.action);
                WriteIdentity(writer, request.handle);
                request.writeMembers(writer, request.state);
                writer.WriteEndObject();
            }
        );

    internal static string RequestJson(string action, PlatformViewHandle handle) =>
        RequestJson(action, handle, 0, static (_, _) => { });

    private static void WriteIdentity(Utf8JsonWriter writer, PlatformViewHandle h)
    {
        writer.WriteStartObject("identity");
        writer.WriteString("owner", h.OwnerViewId.ToString());
        writer.WriteString("id", h.InstanceId.ToString());
        writer.WriteString("generation", h.InstanceGeneration.ToString());
        writer.WriteEndObject();
    }

    private async Task<string> Request(string payload)
    {
        string json;
        try
        {
            json = await RequestAsync(_hostId, payload);
        }
        catch (JSException transportError)
        {
            throw new WebViewException(
                WebViewError.ProcessFailed,
                "DOM control transport failed: " + transportError.Message
            );
        }
        using var result = JsonDocument.Parse(json);
        if (result.RootElement.TryGetProperty("error", out var error))
        {
            throw new WebViewException(
                (WebViewError)error.GetInt32(),
                result.RootElement.GetProperty("message").GetString()!
            );
        }

        return json;
    }

    private async ValueTask Cleanup(string payload)
    {
        try
        {
            await Request(payload);
        }
        catch (WebViewException error) when (error.Code == WebViewError.Closed)
        { /* Main owner already reclaimed its DOM. */
        }
    }

    internal static async Task DrainAsync()
    {
        Task[] pending;
        lock (Retirements)
        {
            pending = Retirements.ToArray();
            Retirements.Clear();
        }
        await Task.WhenAll(pending);
    }

    private sealed class Factory(BrowserPlatformViewHost? host) : IPlatformViewFactory
    {
        public string ViewType => "doroti/webview";

        public PlatformViewSupport QuerySupport(PlatformViewRequest request) =>
            new(
                "browser/dom",
                "iframe",
                ViewType,
                host?._closed != true
                    && request.ViewType == ViewType
                    && request.Composition == PlatformViewComposition.InterleavedComposition
                    && (request.Effects & ~PlatformViewEffects.RectClip) == 0,
                PlatformViewComposition.InterleavedComposition,
                PlatformViewEffects.RectClip,
                WebViewCommands: true,
                NativeBackdropBlur: host?._effects.LiveSourceSampling == true,
                Capabilities: new(
                    PlatformViewRepresentation.Dom,
                    PlatformViewTransport.CpuUpload,
                    PlatformViewInputPolicy.DirectNative,
                    host?._effects ?? PlatformEffectSupport.Unsupported
                ),
                Reason: "Stable iframe + bounded worker raster upload. BrowserDefault profile only; no cross-origin JS/history, private profile, physical atomicity or native GestureArena."
            );

        public async ValueTask<IPlatformViewInstance> CreateAsync(
            PlatformViewHandle handle,
            ReadOnlyMemory<byte> parameters,
            Action<PlatformViewHandle> focused,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var owner =
                host ?? Hosts.Values.Single(h => h.Coordinator.OwnerViewId == handle.OwnerViewId);
            var text = Encoding.UTF8.GetString(parameters.Span);
            var options = text.StartsWith(WebViewOptions.Prefix, StringComparison.Ordinal)
                ? JsonSerializer.Deserialize(
                    text[WebViewOptions.Prefix.Length..],
                    WebViewJsonContext.Default.WebViewOptions
                )!
                : new WebViewOptions(Html: text, Profile: WebViewProfile.BrowserDefault);
            options.Validate();
            await owner.Request(CreateRequestJson(handle, ViewType, options));
            var instance = new Instance(owner, handle, focused);
            owner._instances.Add(handle, instance);
            return instance; // coordinator disposes a late successful creation after cancellation/close
        }
    }

    private sealed class Instance(
        BrowserPlatformViewHost host,
        PlatformViewHandle handle,
        Action<PlatformViewHandle> focused
    ) : IPlatformViewInstance, IPlatformWebViewInstance
    {
        private int _requests;
        private long _sequence;
        private readonly CancellationTokenSource _lifetime = new();
        internal Action<PlatformViewHandle> Focused => focused;
        public event Action<WebViewEvent>? WebViewChanged;

        internal void Notify(WebViewEvent value) => WebViewChanged?.Invoke(value);

        public async Task<WebViewResult> ExecuteAsync(
            WebViewCommand command,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (
                !Enum.IsDefined(command.Operation)
                || Encoding.UTF8.GetByteCount(command.Text ?? "") > 2 * 1024 * 1024
            )
            {
                throw new WebViewException(
                    WebViewError.InvalidRequest,
                    "Invalid operation or command larger than 2 MiB."
                );
            }

            if (_lifetime.IsCancellationRequested)
            {
                throw new WebViewException(WebViewError.Closed, "WebView is closed.");
            }

            if (++_requests > 32)
            {
                _requests--;
                throw new WebViewException(WebViewError.Busy, "WebView has 32 pending requests.");
            }
            var requestId = ++_sequence;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _lifetime.Token
            );
            try
            {
                var result = await host.Request(CommandRequestJson(handle, command))
                    .WaitAsync(TimeSpan.FromSeconds(30), linked.Token);
                return (
                    JsonSerializer.Deserialize(result, WebViewJsonContext.Default.WebViewResult)
                    ?? throw new InvalidDataException("Missing WebView result.")
                ) with
                {
                    RequestId = requestId,
                };
            }
            catch (TimeoutException)
            {
                throw new WebViewException(
                    WebViewError.Timeout,
                    "WebView command exceeded 30 seconds."
                );
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                throw new WebViewException(WebViewError.Closed, "WebView closed during a command.");
            }
            finally
            {
                _requests--;
            }
        }

        public ValueTask ApplyAsync(PlatformViewPlacement placement) =>
            throw new NotSupportedException(
                "Browser attachment is committed by the owning scene frame, not an independent placement call."
            );

        public ValueTask DetachAsync() =>
            host.Cleanup(RequestJson("hide", handle));

        public ValueTask DisableInputAsync() =>
            host.Cleanup(RequestJson("disable", handle));

        public async ValueTask SetFocusAsync(bool focused) =>
            await host.Request(
                RequestJson(
                    "focus",
                    handle,
                    focused,
                    static (writer, focused) => writer.WriteBoolean("focused", focused)
                )
            );

        public async ValueTask DisposeAsync()
        {
            _lifetime.Cancel();
            try
            {
                await host.Cleanup(RequestJson("remove", handle));
            }
            finally
            {
                host._instances.Remove(handle);
                WebViewChanged = null;
            }
        }
    }

    internal unsafe void Draw(
        SkiaSceneRenderer renderer,
        SKCanvas canvas,
        IReadOnlyList<SceneCommand> commands,
        DorotiFrameDescriptor descriptor,
        int width,
        int height
    )
    {
        if (_pending is not null)
        {
            throw new InvalidOperationException("An unacknowledged DOM frame is still live.");
        }

        var token = new PlatformCompositionToken(
            descriptor.ViewId,
            descriptor.MetricsGeneration,
            ++_frame,
            descriptor.ResizeTargetGeneration,
            descriptor.DeviceScaleX,
            descriptor.DeviceScaleY
        );
        var plan = PlatformCompositionPlanner.Build(
            commands,
            token,
            Coordinator,
            effects: _effects
        );
        _nextRasters = [];
        var scope = SkiaPlatformRasterContent.CacheScope.From(
            token,
            width,
            height,
            renderer.PlatformBackgroundColor
        );
        try
        {
            var views = new List<FrameView>();
            var shields = new List<FrameShield>();
            var effects = new List<FrameEffect>();
            var mixed = plan.Parts.Any(p => p is not PlatformRasterSegment);
            var rasterSlices = mixed ? PlanRasterSlices(plan, width, height) : [];
            var needsCommit = mixed || _composed;
            _nextComposed = mixed;
            long bytes = 0;
            var benchmark = _rasterBenchmark is "rgba" or "bitmap";
            var bitmapCandidate = _rasterBenchmark == "bitmap" && DorotiWebWorkerSurface.CanCaptureCompositionRaster;
            var reused = 0;
            var cpuDrawMs = 0.0;
            var rgbaMs = 0.0;
            var gpuDrawAndSubmitMs = 0.0;
            foreach (var part in plan.Parts)
            {
                switch (part)
                {
                    case PlatformRasterSegment raster when !mixed:
                        renderer.DrawPlatformRasterSegment(canvas, raster.Commands, width, height);
                        break;
                    case PlatformRasterSegment raster:
                    {
                        var slices = rasterSlices[raster.PaintOrder];
                        for (var index = 0; index < slices.Count; index++)
                        {
                            var slice = slices[index];
                            var bounds = slice.Bounds;
                            var order = (raster.PaintOrder * RasterSlots) + index;
                            if (bounds.Width <= 0 || bounds.Height <= 0)
                            {
                                continue;
                            }

                            bytes += (long)bounds.Width * bounds.Height * 4;
                            if (bytes > RasterByteBudget)
                            {
                                throw new NotSupportedException(
                                    "Browser composition exceeds the 64 MiB raster frame budget."
                                );
                            }

                            _nextRasters.Add(order, new(scope, slice));
                            var texture = ContainsTexture(slice.Commands);
                            if (
                                !texture
                                && _rasters.TryGetValue(order, out var prior)
                                && SkiaPlatformRasterContent.CanReuse(
                                    prior.Scope,
                                    prior.Slice,
                                    scope,
                                    slice
                                )
                            )
                            {
                                reused++;
                                StageRaster(
                                    order,
                                    bounds.Left / descriptor.DeviceScaleX,
                                    bounds.Top / descriptor.DeviceScaleY,
                                    bounds.Width / descriptor.DeviceScaleX,
                                    bounds.Height / descriptor.DeviceScaleY,
                                    bounds.Width,
                                    bounds.Height,
                                    []
                                );
                                continue;
                            }
                            if (texture || bitmapCandidate)
                            {
                                var gpuStart = benchmark ? Stopwatch.GetTimestamp() : 0;
                                // External textures use the same GPU capture. The benchmark
                                // also captures ordinary noncached raster slices.
                                canvas.Clear(
                                    raster.PaintOrder == 0
                                        ? renderer.PlatformBackgroundColor
                                        : SKColors.Transparent
                                );
                                renderer.DrawPlatformRasterSegment(
                                    canvas,
                                    slice.Commands,
                                    width,
                                    height
                                );
                                DorotiWebWorkerSurface.CaptureTextureRaster(
                                    canvas,
                                    order,
                                    bounds,
                                    descriptor.DeviceScaleX,
                                    descriptor.DeviceScaleY
                                );
                                if (benchmark) gpuDrawAndSubmitMs += Stopwatch.GetElapsedTime(gpuStart).TotalMilliseconds;
                                continue;
                            }
                            var drawStart = benchmark ? Stopwatch.GetTimestamp() : 0;
                            using var bitmap = new SKBitmap(
                                new SKImageInfo(
                                    bounds.Width,
                                    bounds.Height,
                                    SKColorType.Rgba8888,
                                    SKAlphaType.Premul
                                )
                            );
                            using var target = new SKCanvas(bitmap);
                            target.Clear(
                                raster.PaintOrder == 0
                                    ? renderer.PlatformBackgroundColor
                                    : SKColors.Transparent
                            );
                            target.Translate(-bounds.Left, -bounds.Top);
                            renderer.DrawPlatformRasterSegment(
                                target,
                                slice.Commands,
                                width,
                                height
                            );
                            target.Flush();
                            if (benchmark) cpuDrawMs += Stopwatch.GetElapsedTime(drawStart).TotalMilliseconds;
                            var rgbaStart = benchmark ? Stopwatch.GetTimestamp() : 0;
                            var pixels = new byte[checked(bounds.Width * bounds.Height * 4)];
                            using var image = SKImage.FromBitmap(bitmap);
                            fixed (byte* destination = pixels)
                            {
                                if (
                                    !image.ReadPixels(
                                        new SKImageInfo(
                                            bounds.Width,
                                            bounds.Height,
                                            SKColorType.Rgba8888,
                                            SKAlphaType.Unpremul
                                        ),
                                        (nint)destination,
                                        bounds.Width * 4,
                                        0,
                                        0
                                    )
                                )
                                {
                                    throw new InvalidOperationException(
                                        "Browser raster RGBA conversion failed."
                                    );
                                }
                            }
                            if (benchmark) rgbaMs += Stopwatch.GetElapsedTime(rgbaStart).TotalMilliseconds;

                            StageRaster(
                                order,
                                bounds.Left / descriptor.DeviceScaleX,
                                bounds.Top / descriptor.DeviceScaleY,
                                bounds.Width / descriptor.DeviceScaleX,
                                bounds.Height / descriptor.DeviceScaleY,
                                bounds.Width,
                                bounds.Height,
                                pixels
                            );
                        }
                        break;
                    }
                    case PlatformNativeSegment native:
                        var p = native.Placement;
                        views.Add(
                            new(
                                p.Handle,
                                Map(p.Bounds, p.Transform),
                                p.Clip,
                                p.Visible,
                                p.PaintOrder * RasterSlots
                            )
                        );
                        break;
                    case PlatformShieldSegment shield:
                        var s = shield.Shield;
                        shields.Add(
                            new(
                                s.PaintOrder.ToString(),
                                Map(s.Bounds, s.Transform),
                                s.Clip,
                                s.PaintOrder * RasterSlots,
                                s.Debug
                            )
                        );
                        break;
                    case PlatformBackdropSegment effect:
                        if (effect.SigmaX != effect.SigmaY)
                        {
                            throw new NotSupportedException(
                                "CSS backdrop requires isotropic blur."
                            );
                        }

                        effects.Add(
                            new(
                                effect.PaintOrder.ToString(),
                                effect.Bounds,
                                effect.PaintOrder * RasterSlots,
                                effect.SigmaX / 16,
                                effect.Style?.Saturation ?? 1
                            )
                        );
                        break;
                }
            }
            if (!needsCommit)
            {
                plan.Dispose();
                return;
            }
            StageFrame(
                FrameJson(
                    token,
                    views,
                    shields,
                    effects,
                    benchmark ? new(reused, cpuDrawMs, rgbaMs, gpuDrawAndSubmitMs) : null
                )
            );
            _pending = plan;
        }
        catch
        {
            plan.Dispose();
            throw;
        }
    }

    private static Dictionary<int, IReadOnlyList<SkiaPlatformRasterContent.Slice>> PlanRasterSlices(
        PlatformCompositionPlan plan,
        int width,
        int height
    )
    {
        var result = new Dictionary<int, IReadOnlyList<SkiaPlatformRasterContent.Slice>>();
        foreach (var raster in plan.Parts.OfType<PlatformRasterSegment>())
        {
            var slices =
                raster.PaintOrder == 0
                    ? Whole(raster)
                    : SkiaPlatformRasterContent.Split(raster.Commands, width, height);
            result.Add(raster.PaintOrder, slices.Count <= RasterSlots ? slices : Whole(raster));
        }
        // Overlapping independent slices can occupy more memory than one union.
        // Keep scenes that fitted the original budget working at high DPR.
        if (
            result.Values.SelectMany(s => s).Sum(s => (long)s.Bounds.Width * s.Bounds.Height * 4)
            > RasterByteBudget
        )
        {
            foreach (var raster in plan.Parts.OfType<PlatformRasterSegment>())
            {
                result[raster.PaintOrder] = Whole(raster);
            }
        }

        return result;

        IReadOnlyList<SkiaPlatformRasterContent.Slice> Whole(PlatformRasterSegment raster) =>
            [
                new(
                    raster.Commands,
                    raster.PaintOrder == 0
                        ? new(0, 0, width, height)
                        : SkiaPlatformRasterContent.Coverage(raster.Commands, width, height)
                ),
            ];
    }

    internal readonly record struct FrameView(
        PlatformViewHandle Handle,
        Rect Bounds,
        Rect? Clip,
        bool Visible,
        int Order
    );

    internal readonly record struct FrameShield(string Id, Rect Bounds, Rect? Clip, int Order, bool Debug);

    internal readonly record struct FrameEffect(
        string Id,
        Rect Bounds,
        int Order,
        double Strength,
        double Saturation
    );

    internal readonly record struct FrameRasterMetrics(
        int Reused,
        double CpuDrawMs,
        double RgbaMs,
        double GpuDrawAndSubmitMs
    );

    internal static string CreateRequestJson(
        PlatformViewHandle handle,
        string viewType,
        WebViewOptions options
    ) =>
        RequestJson(
            "create",
            handle,
            (viewType, options),
            static (writer, create) =>
            {
                writer.WriteString("viewType", create.viewType);
                writer.WritePropertyName("options");
                JsonSerializer.Serialize(writer, create.options, WebViewJsonContext.Default.WebViewOptions);
            }
        );

    internal static string CommandRequestJson(PlatformViewHandle handle, WebViewCommand command) =>
        RequestJson(
            "command",
            handle,
            command,
            static (writer, command) =>
            {
                writer.WritePropertyName("command");
                JsonSerializer.Serialize(writer, command, BrowserRequestJsonContext.Default.WebViewCommand);
            }
        );

    // The placement the DOM owner commits together with this frame's pixels.
    internal static string FrameJson(
        PlatformCompositionToken token,
        IReadOnlyList<FrameView> views,
        IReadOnlyList<FrameShield> shields,
        IReadOnlyList<FrameEffect> effects,
        FrameRasterMetrics? rasterMetrics
    ) =>
        BrowserJson.Text(
            (token, views, shields, effects, rasterMetrics),
            static (writer, frame) =>
            {
                writer.WriteStartObject();
                writer.WriteNumber("version", 2);
                writer.WriteString("owner", frame.token.OwnerViewId.ToString());
                writer.WriteNumber("epoch", frame.token.ViewEpoch);
                writer.WriteNumber("surfaceGeneration", frame.token.SurfaceGeneration);
                writer.WriteNumber("frame", frame.token.FrameNumber);
                writer.WriteStartArray("views");
                foreach (var view in frame.views)
                {
                    writer.WriteStartObject();
                    WriteIdentity(writer, view.Handle);
                    WriteBounds(writer, "bounds", view.Bounds);
                    WriteBounds(writer, "clip", view.Clip);
                    writer.WriteBoolean("visible", view.Visible);
                    writer.WriteNumber("order", view.Order);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteStartArray("shields");
                foreach (var shield in frame.shields)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", shield.Id);
                    WriteBounds(writer, "bounds", shield.Bounds);
                    WriteBounds(writer, "clip", shield.Clip);
                    writer.WriteNumber("order", shield.Order);
                    writer.WriteBoolean("debug", shield.Debug);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteStartArray("effects");
                foreach (var effect in frame.effects)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", effect.Id);
                    WriteBounds(writer, "bounds", effect.Bounds);
                    writer.WriteNumber("order", effect.Order);
                    writer.WriteNumber("strength", effect.Strength);
                    writer.WriteString("tint", "#00000000");
                    writer.WriteNumber("saturation", effect.Saturation);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                if (frame.rasterMetrics is { } metrics)
                {
                    writer.WriteStartObject("rasterMetrics");
                    writer.WriteNumber("reused", metrics.Reused);
                    writer.WriteNumber("cpuDrawMs", metrics.CpuDrawMs);
                    writer.WriteNumber("rgbaMs", metrics.RgbaMs);
                    writer.WriteNumber("gpuDrawAndSubmitMs", metrics.GpuDrawAndSubmitMs);
                    writer.WriteEndObject();
                }
                else
                {
                    writer.WriteNull("rasterMetrics");
                }
                writer.WriteEndObject();
            }
        );

    private static void WriteBounds(Utf8JsonWriter writer, string name, Rect? bounds)
    {
        if (bounds is not { } r)
        {
            writer.WriteNull(name);
            return;
        }

        writer.WriteStartObject(name);
        writer.WriteNumber("left", r.left);
        writer.WriteNumber("top", r.top);
        writer.WriteNumber("width", Math.Max(0, r.width));
        writer.WriteNumber("height", Math.Max(0, r.height));
        writer.WriteEndObject();
    }

    private static bool ContainsTexture(IReadOnlyList<SceneCommand> commands) =>
        commands.Any(command =>
            command.Operation == SceneOp.texture
            || command.RetainedCommands is { } retainedCommands
                && ContainsTexture(retainedCommands)
        );

    private static Rect Map(Rect rect, PlatformViewTransform transform)
    {
        if (!transform.IsAxisAligned)
        {
            throw new NotSupportedException(
                "Browser platform views require axis-aligned placements."
            );
        }

        var a = transform.Map(rect.topLeft);
        var b = transform.Map(rect.bottomRight);
        return new(a.dx, a.dy, b.dx, b.dy);
    }

    internal void Complete(bool accepted = false)
    {
        if (_pending is not null && accepted && Coordinator.RecordPlacementReceipt(_pending))
        {
            _composed = _nextComposed;
            _rasters = _nextRasters;
        }
        _nextRasters = [];
        _pending?.Dispose();
        _pending = null;
    }

    public void Dispose()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        Complete();
        _rasters.Clear();
        Hosts.Remove(_hostId);
        Coordinator.Dispose();
        lock (Retirements)
        {
            Retirements.Add(Coordinator.DisposalCompletion);
        }
    }

    [JSImport("platformViewRequest", "doroti.web")]
    private static partial Task<string> RequestAsync(int hostId, string json);

    [JSImport("stagePlatformFrame", "doroti.web")]
    private static partial void StageFrame(string json);

    [JSImport("stagePlatformRaster", "doroti.web")]
    private static partial void StageRaster(
        int order,
        double left,
        double top,
        double width,
        double height,
        int pixelWidth,
        int pixelHeight,
        byte[] pixels
    );
}
