using Doroti.Skia.RuntimeEffects;
using Doroti.Ui;
using SkiaSharp;
using BlendMode = Doroti.Ui.BlendMode;
using Rect = Doroti.Ui.Rect;
using UiColor = Doroti.Ui.Color;
using UiImage = Doroti.Ui.Image;
using UiPath = Doroti.Ui.Path;

namespace Doroti.Skia.Rendering;

public sealed partial class SkiaSceneRenderer
    : ISceneHostCapability,
        IParagraphHostCapability,
        IFontHostCapability,
        IImageHostCapability,
        ISceneRasterizationHostCapability,
        ITextureHostCapability,
        ISemanticsHostCapability,
        IDisposable
{
    private const int PictureRasterWarmupFrames = 2;
    private const int PictureRasterComplexityThreshold = 8;
    private const int MaxImageFilterResources = 64;
    private const int MaxPictureRasterCacheEntries = 24;
    private readonly long _maxPictureRasterPixels;
    private readonly long _maxFilterSurfacePixels;
    private readonly int _filterCaptureAlignment;
    private const int MaxTextRenderEntries = 256;
    private const long MaxCacheablePicturePixels = 4L * 1024 * 1024;
    private const int MaxPictureRasterWarmups = 128;
    private const long PictureWarmupLifetimeFrames = 120;
    private const long PromotionBudgetMicroseconds = 2000;
    private readonly ulong _viewId;
    private readonly ISkiaSceneRendererHost _host;
    private readonly UiColor? _lightBackgroundColor;
    private readonly UiColor? _darkBackgroundColor;
    private readonly string _targetIdentity;
    private readonly string _runtimeEffectBackend;
    private readonly string _diagnosticsBackend;
    private readonly bool _enablePictureRasterCache;
    private readonly SkiaFallbackFontCollection _fallbackFonts;
    private readonly bool _ownsFallbackFonts;
    private SKColor _backgroundColor;
    private double _shadowDeviceScale = 1; // Scoped by _paintGate; offscreen pictures use logical pixels.
    private readonly object _gate = new();
    private readonly object _paintGate = new();
    private readonly Dictionary<TextRenderKey, TextRenderResources> _textRenderResources = [];
    private readonly LinkedList<TextRenderKey> _textRenderOrder = new();
    private long _textCacheHits,
        _textCacheMisses,
        _textCacheEvictions;
    private long _fontGeneration;
    private readonly RetainedSemanticsProjection _semantics = new();
    private readonly Dictionary<long, PictureRasterCacheEntry> _pictureRasterCache = new();
    private readonly Dictionary<long, PictureRasterWarmup> _pictureRasterWarmups = new();
    private readonly LinkedList<long> _pictureRasterWarmupOrder = new();
    private readonly Dictionary<ImageFilterSnapshot, SKImageFilter> _imageFilterResources = [];
    private readonly DorotiFrameTerminalLedger _terminalLedger = new();
    private readonly Dictionary<long, SceneFrame> _rasterizedFrames = [];
    private SceneFrame? _pendingFrame;
    private SceneFrame? _presentedFrame;
    private Action? _invalidate;
    private long _submitted;
    private long _presented;
    private long _sceneAccepted;
    private long _causalPaintAttempts;
    private long _replayed;
    private long _failed;
    private long _superseded;
    private long _dropped;
    private long _nextSceneSequence;
    private long _lastSubmittedInputSequence;
    private long _lastPresentedInputSequence;
    private long _contextGeneration;
    private readonly object _runtimeEffectContextOwner = new();
    private long _shaderImageFiltersRendered;
    private long _pictureRasterUseSequence;
    private long _pictureRasterPixels;
    private long _pictureRasterCacheHits;
    private long _pictureRasterCacheMisses;
    private long _pictureRasterCacheEntries;
    private long _promotionMicroseconds;
    private bool _deferPictureRasterPromotions;
    private long _promotionMaximumMicroseconds;
    private long _paragraphCount;
    private long _paragraphMicroseconds;
    private long _rasterFrame;
    private int _framePromotions;
    private long _framePromotionPixels;
    private long _framePromotionMicroseconds;
    private bool _semanticsEnabled;
    private bool _disposed;
    private DorotiFrameTrace _frameTrace = new();

    private string RuntimeEffectBackend => $"{_runtimeEffectBackend}/{_viewId}";

    public SkiaSceneRenderer(
        ulong viewId,
        ISkiaSceneRendererHost host,
        UiColor? backgroundColor,
        UiColor? darkBackgroundColor,
        string targetIdentity,
        string runtimeEffectBackend,
        string diagnosticsBackend,
        bool enablePictureRasterCache = true,
        SkiaFallbackFontCollection? fallbackFonts = null,
        long pictureRasterCachePixels = 16L * 1024 * 1024,
        long filterSurfaceCachePixels = 32L * 1024 * 1024,
        int filterCaptureAlignment = 1
    )
    {
        SkiaPathGeometry.Register();
        ArgumentOutOfRangeException.ThrowIfNegative(pictureRasterCachePixels);
        _maxPictureRasterPixels = pictureRasterCachePixels;
        ArgumentOutOfRangeException.ThrowIfNegative(filterSurfaceCachePixels);
        _maxFilterSurfacePixels = filterSurfaceCachePixels;
        if (filterCaptureAlignment < 1 || filterCaptureAlignment > 64
            || (filterCaptureAlignment & (filterCaptureAlignment - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(filterCaptureAlignment));
        _filterCaptureAlignment = filterCaptureAlignment;
        _viewId = viewId;
        _host = host;
        _textureOwnerContext = SynchronizationContext.Current;
        _textures = new PixelTextureRegistry(RequestTextureFrame);
        _lightBackgroundColor = backgroundColor;
        _darkBackgroundColor = darkBackgroundColor;
        _targetIdentity = targetIdentity;
        _runtimeEffectBackend = runtimeEffectBackend;
        _diagnosticsBackend = diagnosticsBackend;
        _enablePictureRasterCache = enablePictureRasterCache;
        _fallbackFonts = fallbackFonts ?? new SkiaFallbackFontCollection();
        _ownsFallbackFonts = fallbackFonts is null;
        _fallbackFonts.Changed += InvalidateFontResources;
        _backgroundColor = ResolveBackgroundColor(_host.Configuration.platformBrightness);
        _host.SemanticsAction += HandleSemanticsAction;
        _host.InputReceived += HandleInput;
        _host.ConfigurationChanged += HandleConfigurationChanged;
    }

    private Action<SemanticsActionEvent>? _action;
    public event Action<SemanticsActionEvent>? Action
    {
        add => _action += value;
        remove => _action -= value;
    }

    /// <summary>
    /// Observes terminal native paint submissions.  It is intentionally a
    /// receipt rather than a scheduling callback: the scene descriptor keeps
    /// the immutable identity captured when the framework built it.
    /// </summary>
    public event Action<SkiaFrameReceipt>? FrameReceipt;

    /// <summary>Optional native compositor entry point, called under the render lock after exact-frame validation.
    /// The host must draw every raster part and retain native resources until its GPU work retires.</summary>
    public Action<
        SKCanvas,
        IReadOnlyList<SceneCommand>,
        DorotiFrameDescriptor,
        int,
        int
    >? PlatformScenePainter { get; set; }
    public SKColor PlatformBackgroundColor => _backgroundColor;

    /// <summary>Keep vector replay during scrolling instead of allocating new offscreen cache surfaces.
    /// Already compatible raster images remain reusable. Hosts opt in without changing native scroll policy.</summary>
    public bool DeferPictureRasterPromotionsDuringScroll { get; init; }

    public SkiaFrameDiagnostics Diagnostics
    {
        get
        {
            var imageFilterSurfaces = DorotiSkiaImageFilterRenderer.Diagnostics;
            lock (_gate)
            {
                return new(
                    _submitted,
                    _presented,
                    _replayed,
                    _failed,
                    _contextGeneration,
                    _host.SurfaceGeneration,
                    _pendingFrame is not null,
                    Volatile.Read(ref _shaderImageFiltersRendered),
                    _diagnosticsBackend,
                    _superseded,
                    _dropped,
                    _host.InputSequence,
                    _lastSubmittedInputSequence,
                    _lastPresentedInputSequence,
                    imageFilterSurfaces.Created,
                    imageFilterSurfaces.Reused,
                    imageFilterSurfaces.Active,
                    imageFilterSurfaces.CacheHits,
                    imageFilterSurfaces.CacheMisses,
                    Volatile.Read(ref _pictureRasterCacheHits),
                    Volatile.Read(ref _pictureRasterCacheMisses),
                    Volatile.Read(ref _pictureRasterCacheEntries),
                    _frameTrace.Snapshot(),
                    _sceneAccepted,
                    _causalPaintAttempts,
                    _terminalLedger.Diagnostics,
                    new(
                        _pictureRasterCacheMisses,
                        _promotionMicroseconds,
                        _promotionMaximumMicroseconds,
                        _paragraphCount,
                        _paragraphMicroseconds,
                        _pictureRasterWarmups.Count,
                        _pictureRasterPixels,
                        _textRenderResources.Count,
                        _pictureCommandHits,
                        _pictureCommandRecordings,
                        _pictureCommandCache.Count,
                        _pictureCommandCount,
                        _pictureCommandBytes,
                        _textCacheHits,
                        _textCacheMisses,
                        _textCacheEvictions,
                        _fontGeneration,
                        MaxTextRenderEntries,
                        _maxPictureRasterPixels
                    )
                );
            }
        }
    }

    public SkiaCacheMemoryDiagnostics CaptureCacheMemory()
    {
        lock (_paintGate)
        {
            var filters = DorotiSkiaImageFilterRenderer.CaptureSurfaceMemory(
                RuntimeEffectBackend, _contextGeneration, _runtimeEffectContextOwner);
            return new(
                _textRenderResources.Count,
                MaxTextRenderEntries,
                _textRenderResources.Values.Sum(value => value.FontResources),
                _textRenderResources.Values.Sum(value => value.EstimatedBytes),
                _textCacheHits,
                _textCacheMisses,
                _textCacheEvictions,
                _fontGeneration,
                _pictureRasterCache.Count,
                _pictureRasterPixels * 4,
                _maxPictureRasterPixels * 4,
                filters.Entries,
                filters.Pixels * 4,
                _maxFilterSurfacePixels * 4
            );
        }
    }

    public void AttachFrameworkTrace(DorotiFrameTrace frameTrace)
    {
        ArgumentNullException.ThrowIfNull(frameTrace);
        lock (_gate)
        {
            _frameTrace = frameTrace;
        }
    }

    public void AttachSurface(Action invalidate)
    {
        ArgumentNullException.ThrowIfNull(invalidate);
        ObjectDisposedException.ThrowIf(_disposed, this);
        bool hasFrame;
        long contextGeneration;
        lock (_paintGate)
        {
            lock (_gate)
            {
                _invalidate = invalidate;
                _contextGeneration++;
                contextGeneration = _contextGeneration;
                hasFrame = _pendingFrame is not null || _presentedFrame is not null;
            }
            DorotiSkiaRuntimeEffects.InvalidateContext(
                RuntimeEffectBackend,
                contextGeneration,
                _runtimeEffectContextOwner
            );
            DorotiSkiaImageFilterRenderer.InvalidateContext(
                RuntimeEffectBackend,
                contextGeneration,
                _runtimeEffectContextOwner
            );
            ClearPictureRasterCache();
        }
        if (hasFrame)
        {
            invalidate();
        }
    }

    /// <summary>
    /// Releases GPU images and temporary render targets that were recorded
    /// against the current native window surface before that surface is
    /// destroyed and recreated. The Skia/GL context itself remains current.
    /// </summary>
    public void InvalidateWindowSurfaceResources()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_paintGate)
        {
            DorotiSkiaImageFilterRenderer.InvalidateSurface(
                RuntimeEffectBackend,
                _contextGeneration,
                _runtimeEffectContextOwner
            );
            ClearPictureRasterCache();
        }
    }

    /// <summary>
    /// Advances the renderer context identity and releases every cached GPU
    /// resource before the host destroys and recreates its native GL context.
    /// </summary>
    public void InvalidateGpuContextResources()
    {
        _featureGpuBackend = null;
        ObjectDisposedException.ThrowIf(_disposed, this);
        long contextGeneration;
        lock (_paintGate)
        {
            lock (_gate)
            {
                _contextGeneration++;
                contextGeneration = _contextGeneration;
            }
            DorotiSkiaRuntimeEffects.InvalidateContext(
                RuntimeEffectBackend,
                contextGeneration,
                _runtimeEffectContextOwner
            );
            DorotiSkiaImageFilterRenderer.InvalidateContext(
                RuntimeEffectBackend,
                contextGeneration,
                _runtimeEffectContextOwner
            );
            foreach (var filter in _imageFilterResources.Values)
            {
                filter.Dispose();
            }

            _imageFilterResources.Clear();
            ClearPictureRasterCache();
        }
    }

    /// <summary>
    /// Completes rasterized scenes that cannot cross presentation because the
    /// native GPU context was lost. This must run before context invalidation.
    /// </summary>
    public void FailOutstandingGpuPaints(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (_disposed)
        {
            return;
        }

        List<SkiaFrameReceipt> receipts = [];
        lock (_gate)
        {
            foreach (var pair in _rasterizedFrames.ToArray())
            {
                var frame = pair.Value;
                if (
                    MarkTerminal(frame, DorotiFrameTerminal.failed, reason, _host.SurfaceGeneration)
                )
                {
                    var completion = new SkiaPaintCompletion(
                        frame.InputSequence,
                        frame.SceneSequence,
                        _host.SurfaceGeneration,
                        IsNewFrame: true,
                        frame.Descriptor
                    );
                    receipts.Add(
                        CreateFrameReceipt(
                            completion,
                            DorotiFrameTerminal.failed,
                            SkiaPaintDisposition.exact,
                            reason
                        )
                    );
                }
            }
            _rasterizedFrames.Clear();
        }
        foreach (var receipt in receipts)
        {
            PublishFrameReceipt(receipt);
        }
    }

    private DorotiSceneOwner? _sceneOwner;
    public void BindOwner(DorotiSceneOwner owner)
    {
        if (owner.ViewId != _viewId || owner.ApplicationId == Guid.Empty || owner.Generation <= 0)
            throw new InvalidOperationException("Renderer scene owner is invalid.");
        lock (_gate)
        {
            if (_sceneOwner is { } existing && existing != owner)
                throw new InvalidOperationException("A renderer cannot be rebound to another application/view incarnation.");
            _sceneOwner = owner;
        }
    }

    public void Submit(
        ulong viewId,
        DorotiSceneSubmission submission,
        DorotiUiInvocation invocation
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(submission);
        var scene = submission.Scene;
        ArgumentNullException.ThrowIfNull(scene);
        var owner = _sceneOwner ?? PlatformDispatcher.current?.views.SingleOrDefault(view => view.viewId == _viewId)?.SceneOwner;
        if (viewId != _viewId || scene.ViewId != _viewId || (owner is not null && scene.Owner != owner) ||
            (submission.BuildToken?.Owner is { } buildOwner && buildOwner != scene.Owner))
        {
            throw new DorotiCapabilityException(
                DorotiCapabilityIds.GraphicsScene,
                viewId,
                invocation,
                "scene/view ownership mismatch",
                _targetIdentity
            );
        }

        Action? invalidate;
        var timestamp = DorotiFrameClock.Now;
        lock (_gate)
        {
            var sceneSequence = ++_nextSceneSequence;
            _terminalLedger.Register(sceneSequence);
            var inputSequence = _host.InputSequence;
            _sceneAccepted++;
            if (submission.BuildToken is not { } buildToken)
            {
                _terminalLedger.TryComplete(sceneSequence, DorotiFrameTerminal.dropped);
                submission.FrameTransaction?.TryComplete(
                    DorotiFrameTerminal.dropped,
                    "scene submitted outside a framework frame"
                );
                _dropped++;
                _frameTrace.Record(
                    DorotiFramePhase.dropped,
                    _viewId,
                    timestamp,
                    inputSequence,
                    sceneSequence,
                    _host.SurfaceGeneration,
                    $"{DorotiFrameMismatch.missingBuildToken}: scene submitted outside a framework frame",
                    resizeTargetGeneration: _host.ViewEpoch.ResizeTargetGeneration,
                    metricsGeneration: _host.ViewEpoch.MetricsGeneration,
                    contextGeneration: _contextGeneration
                );
                return;
            }
            // The producer hands raster an immutable command array. It never
            // mutates or disposes a scene currently being consumed by Paint.
            var descriptor = DorotiFrameDescriptor.FromBuildToken(buildToken, sceneSequence);
            try
            {
                submission.FrameTransaction?.SceneBuilt(buildToken, descriptor);
            }
            catch (Exception exception)
            {
                _terminalLedger.TryComplete(sceneSequence, DorotiFrameTerminal.failed);
                submission.FrameTransaction?.TryComplete(
                    DorotiFrameTerminal.failed,
                    $"scene transaction admission failed: {exception.Message}"
                );
                throw;
            }
            DorotiFrozenScene snapshot;
            try
            {
                using var consumer = scene.RetainForConsumer(this);
                snapshot = consumer.CaptureTextures(_textures.CaptureFrame);
            }
            catch
            {
                _terminalLedger.TryComplete(sceneSequence, DorotiFrameTerminal.failed);
                submission.FrameTransaction?.TryComplete(DorotiFrameTerminal.failed, "frozen texture admission failed");
                throw;
            }
            var incoming = new SceneFrame(
                sceneSequence,
                inputSequence,
                timestamp,
                descriptor,
                snapshot,
                submission.FrameTransaction
            );
            if (_pendingFrame is { } pending)
            {
                if (descriptor.CompareAdmissionTo(pending.Descriptor) < 0)
                {
                    MarkTerminal(
                        incoming,
                        DorotiFrameTerminal.superseded,
                        "older viewport epoch cannot replace pending scene"
                    );
                    return;
                }
                MarkTerminal(
                    pending,
                    DorotiFrameTerminal.superseded,
                    "latest immutable scene replaced before raster"
                );
            }
            _pendingFrame = incoming;
            invalidate = _invalidate;
            _frameTrace.Record(
                DorotiFramePhase.sceneSubmitted,
                _viewId,
                timestamp,
                inputSequence,
                sceneSequence,
                _host.SurfaceGeneration,
                invocation.ElementId,
                resizeTargetGeneration: descriptor.ResizeTargetGeneration,
                metricsGeneration: descriptor.MetricsGeneration,
                frameworkFrameNumber: descriptor.FrameworkFrameNumber,
                contextGeneration: _contextGeneration
            );
        }
        invalidate?.Invoke();
    }

    public SkiaPaintCompletion? Paint(SKSurface surface, int pixelWidth, int pixelHeight) =>
        Paint(surface, pixelWidth, pixelHeight, _host.ResizeTarget, causalFrameId: 0).Completion;

    public SkiaPaintResult Paint(
        SKSurface surface,
        int pixelWidth,
        int pixelHeight,
        DorotiResizeEpoch desiredTarget
    ) => Paint(surface, pixelWidth, pixelHeight, desiredTarget, causalFrameId: 0);

    /// <summary>
    /// Rasters an exact immutable target under a host-generated causal frame
    /// identifier.  A non-positive identifier is reserved for pre-F6 callers
    /// that only use the legacy paint overload.
    /// </summary>
    public SkiaPaintResult Paint(
        SKSurface surface,
        int pixelWidth,
        int pixelHeight,
        DorotiResizeEpoch desiredTarget,
        long causalFrameId
    ) => Paint(surface, pixelWidth, pixelHeight, desiredTarget, causalFrameId, false);

    /// <summary>Only consumes a new shader scene without native composition.
    /// An unavailable/ineligible scene stays pending; the host must not present a replay.</summary>
    public SkiaPaintResult PaintNewShaderScene(SKSurface surface, int pixelWidth, int pixelHeight,
        DorotiResizeEpoch desiredTarget) => Paint(surface, pixelWidth, pixelHeight, desiredTarget, 0, true);

    public SkiaPaintResult PaintNewShaderScene(SKSurface surface, int pixelWidth, int pixelHeight,
        DorotiResizeEpoch desiredTarget, long causalFrameId) => Paint(surface, pixelWidth, pixelHeight, desiredTarget, causalFrameId, true);

    public bool CanRecordShaderSceneAhead => ShaderSceneAdmission == SkiaShaderSceneAdmission.eligible;

    public bool CanPresentWithoutNativeComposition
    {
        get { lock (_gate) return !_disposed && (_pendingFrame ?? _presentedFrame) is { } frame
            && IsShaderSceneWithoutPlatformViews(frame.Commands); }
    }

    public Action<string, double>? PaintCpuStageMeasured { get; set; }

    public SkiaPaintCompletion? PendingSceneCompletion
    {
        get
        {
            lock (_gate) return !_disposed && _pendingFrame is { } frame
                ? new(frame.InputSequence, frame.SceneSequence, _host.SurfaceGeneration, true, frame.Descriptor)
                : null;
        }
    }

    public SkiaShaderSceneAdmission ShaderSceneAdmission
    {
        get
        {
            lock (_gate)
            {
                if (_disposed || _pendingFrame is not { } frame) return SkiaShaderSceneAdmission.noNewScene;
                if (!IsShaderSceneWithoutPlatformViews(frame.Commands)) return SkiaShaderSceneAdmission.nativeScene;
                var target = _host.ResizeTarget;
                return frame.Descriptor.MatchExact(_host.ViewEpoch, target,
                    target.PhysicalWidth, target.PhysicalHeight, target.DeviceScaleX, target.DeviceScaleY).IsExact
                    ? SkiaShaderSceneAdmission.eligible : SkiaShaderSceneAdmission.viewportMismatch;
            }
        }
    }

    private static bool IsShaderSceneWithoutPlatformViews(IReadOnlyList<SceneCommand> commands) =>
        NativeFrameSceneInspection.IsShaderOnly(commands);

    private SkiaPaintResult Paint(
        SKSurface surface, int pixelWidth, int pixelHeight, DorotiResizeEpoch desiredTarget,
        long causalFrameId, bool requireNewShaderScene
    )
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(desiredTarget);
        if (causalFrameId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(causalFrameId));
        }

        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_paintGate)
        {
            var previousScale = _shadowDeviceScale;
            _featureGpuBackend = SkiaGraphiteSession.CurrentRecording?.GpuEffects ?? SkiaGpuEffectScope.Current;
            _shadowDeviceScale = desiredTarget.DeviceScaleY;
            try
            {
                return PaintCore(surface, pixelWidth, pixelHeight, desiredTarget, causalFrameId, requireNewShaderScene);
            }
            finally
            {
                _shadowDeviceScale = previousScale;
            }
        }
    }

    private SkiaPaintResult PaintCore(
        SKSurface surface,
        int pixelWidth,
        int pixelHeight,
        DorotiResizeEpoch desiredTarget,
        long causalFrameId,
        bool requireNewShaderScene
    )
    {
        SceneFrame? frame;
        DorotiFrozenScene? rasterLease;
        bool isNewFrame;
        lock (_gate)
        {
            if (requireNewShaderScene && (_pendingFrame is null
                || !IsShaderSceneWithoutPlatformViews(_pendingFrame.Commands)))
                return new(SkiaPaintDisposition.superseded, null, _pendingFrame?.Descriptor, DorotiFrameMatchResult.Exact);
            // One latest pending scene plus at most two admitted consumers. A
            // slow consumer keeps its leases; it cannot accumulate raster work.
            if (_pendingFrame is not null && _rasterizedFrames.Count >= 2)
                return new(SkiaPaintDisposition.superseded, null, _pendingFrame.Descriptor, DorotiFrameMatchResult.Exact);
            frame = _pendingFrame;
            isNewFrame = frame is not null;
            if (isNewFrame)
            {
                _pendingFrame = null;
            }
            else
            {
                frame = _presentedFrame;
            }
            // Completion runs on a different owner and can replace/dispose the
            // replay handle after this lock is released. Raster and its GPU
            // recording retain their own handles through actual use.
            rasterLease = frame?.Scene.Retain();
        }
        using var rasterScene = rasterLease;

        var currentEpoch = _host.ViewEpoch;
        var match = frame?.Descriptor.MatchExact(
            currentEpoch,
            desiredTarget,
            pixelWidth,
            pixelHeight,
            desiredTarget.DeviceScaleX,
            desiredTarget.DeviceScaleY
        );
        if (frame is not null && match is { IsExact: false })
        {
            if (isNewFrame)
            {
                lock (_gate)
                {
                    MarkTerminal(
                        frame,
                        DorotiFrameTerminal.superseded,
                        $"{match.MismatchCode}: {match.Detail}"
                    );
                }
            }
            return new(SkiaPaintDisposition.superseded, null, frame.Descriptor, match);
        }

        var canvas = surface.Canvas;
        // Clear every fresh back buffer to the app-owned background color.
        // Its alpha is intentionally preserved: premultiplied composition
        // targets can later reveal a Windows backdrop through this scene.
        // A retained-capacity Windows Vulkan surface can be larger than the
        // current visible client. Clearing the full surface keeps newly
        // revealed parent-clipped pixels on the app background instead of an
        // undefined/black swapchain image.
        canvas.Clear(_backgroundColor);
        if (frame is null)
        {
#if !WINDOWS
            canvas.Flush();
#endif
            return new(SkiaPaintDisposition.empty, null, null, DorotiFrameMatchResult.Exact);
        }
        try
        {
            // Submission snapshots must remain immutable until their consumers
            // retire. A retained scene replay independently latches live texture
            // frames so producer updates do not depend on a widget rebuild.
            using var refreshedTextures = !isNewFrame && frame.HasLiveTextures
                ? rasterScene!.CaptureTextures(_textures.CaptureReplayFrame, refreshLiveTextures: true)
                : null;
            var drawingScene = refreshedTextures ?? rasterScene!;
            // SKSwapChainPanel and TextureView can rotate to a fresh back buffer.
            // Replay the last successful framework scene when no replacement is pending.
            // RenderView's root transform has already converted logical coordinates
            // into physical pixels. Applying host DPR here would scale twice.
            if (SkiaGraphiteSession.CurrentRecording is { } graphite)
            {
                var gpuLease = drawingScene.Retain();
                try { graphite.RecordingFrame.RetainUntilGpuCompletion(gpuLease); }
                catch { gpuLease.Dispose(); throw; }
            }
            var rasterStart = DorotiFrameClock.Now;
            BeginPictureRasterFrame();
            BeginVariableBlurProfileFrame();
            DorotiSkiaImageFilterRenderer.ConfigureSurfaceBudget(
                RuntimeEffectBackend, _contextGeneration, _runtimeEffectContextOwner,
                _maxFilterSurfacePixels);
            DorotiSkiaImageFilterRenderer.BeginFrame(
                RuntimeEffectBackend,
                _contextGeneration,
                _runtimeEffectContextOwner
            );
            _frameTrace.Record(
                DorotiFramePhase.raster,
                _viewId,
                rasterStart,
                frame.InputSequence,
                frame.SceneSequence,
                _host.SurfaceGeneration,
                isNewFrame ? null : "retained scene replay",
                rasterStart - frame.SubmittedAt,
                resizeTargetGeneration: frame.Descriptor.ResizeTargetGeneration,
                metricsGeneration: frame.Descriptor.MetricsGeneration,
                frameworkFrameNumber: frame.Descriptor.FrameworkFrameNumber,
                causalFrameId: causalFrameId,
                contextGeneration: _contextGeneration
            );
            canvas.Save();
            canvas.ClipRect(
                SKRect.Create(pixelWidth, pixelHeight),
                SKClipOperation.Intersect,
                false
            );
            try
            {
                if (PlatformScenePainter is { } painter)
                {
                    painter(canvas, drawingScene.Commands, frame.Descriptor, pixelWidth, pixelHeight);
                }
                else
                {
                    DrawScene(canvas, drawingScene.Commands, pixelWidth, pixelHeight);
                }
            }
            finally
            {
                canvas.Restore();
            }
            var rasterEnd = DorotiFrameClock.Now;
            _frameTrace.Record(
                DorotiFramePhase.rasterEnd,
                _viewId,
                rasterEnd,
                frame.InputSequence,
                frame.SceneSequence,
                _host.SurfaceGeneration,
                "Doroti draw complete",
                rasterEnd - rasterStart,
                resizeTargetGeneration: frame.Descriptor.ResizeTargetGeneration,
                metricsGeneration: frame.Descriptor.MetricsGeneration,
                frameworkFrameNumber: frame.Descriptor.FrameworkFrameNumber,
                causalFrameId: causalFrameId,
                contextGeneration: _contextGeneration
            );
#if !WINDOWS
            var flushStart = System.Diagnostics.Stopwatch.GetTimestamp();
            canvas.Flush();
            PaintCpuStageMeasured?.Invoke("flush", System.Diagnostics.Stopwatch.GetElapsedTime(flushStart).TotalMilliseconds);
#endif
            var surfaceGeneration = _host.SurfaceGeneration;
            if (isNewFrame)
            {
                frame.FrameTransaction?.BackingStoreReady(
                    $"{_targetIdentity}/skia-surface/{surfaceGeneration}",
                    pixelWidth,
                    pixelHeight,
                    desiredTarget.DeviceScaleX,
                    desiredTarget.DeviceScaleY
                );
            }
            lock (_gate)
            {
                if (isNewFrame)
                {
                    _rasterizedFrames[frame.SceneSequence] = frame;
                }
            }
            var completion = new SkiaPaintCompletion(
                frame.InputSequence,
                frame.SceneSequence,
                surfaceGeneration,
                isNewFrame,
                frame.Descriptor,
                causalFrameId
            );
            return new(
                isNewFrame ? SkiaPaintDisposition.exact : SkiaPaintDisposition.replay,
                completion,
                frame.Descriptor,
                match
            );
        }
        catch (DorotiFrameSupersededException superseded)
        {
            lock (_gate)
            {
                if (isNewFrame) MarkTerminal(frame, DorotiFrameTerminal.superseded, superseded.Message);
            }
            return new(SkiaPaintDisposition.superseded, null, frame.Descriptor, match);
        }
        catch
        {
            lock (_gate)
            {
                if (isNewFrame)
                {
                    MarkTerminal(frame, DorotiFrameTerminal.failed, "raster failure");
                }
            }
            throw;
        }
    }

    public void CompletePaint(
        SkiaPaintCompletion completion,
        DorotiFrameTerminal terminal = DorotiFrameTerminal.presented
    )
    {
        if (terminal is not DorotiFrameTerminal.presented and not DorotiFrameTerminal.submitted)
        {
            throw new ArgumentOutOfRangeException(nameof(terminal));
        }

        if (_disposed)
        {
            return;
        }

        SkiaFrameReceipt? receipt = null;
        lock (_gate)
        {
            if (completion.IsNewFrame)
            {
                if (!_rasterizedFrames.Remove(completion.SceneSequence, out var frame))
                {
                    return;
                }

                // Completion callbacks can arrive out of order even when queue
                // work is ordered. Never promote an older scene for later replay.
                if (_presentedFrame is { } latest && frame.Descriptor.CompareAdmissionTo(latest.Descriptor) < 0)
                {
                    MarkTerminal(frame, DorotiFrameTerminal.superseded,
                        "a newer completed scene is already the replay source", completion.SurfaceGeneration);
                    receipt = CreateFrameReceipt(completion, DorotiFrameTerminal.superseded,
                        SkiaPaintDisposition.superseded, "older completion did not replace the replay source");
                }
                else
                {
                    try
                    {
                        frame.FrameTransaction?.VisibleSurfaceCommitted(
                            frame.FrameTransaction.VisibleTargetIdentity
                        );
                    }
                    catch
                    {
                        MarkTerminal(
                            frame,
                            DorotiFrameTerminal.failed,
                            "visible surface transaction commit failed",
                            completion.SurfaceGeneration
                        );
                        throw;
                    }
                    if (
                        !MarkTerminal(
                            frame,
                            terminal,
                            "native frame submitted",
                            completion.SurfaceGeneration
                        )
                    )
                    {
                        return;
                    }

                    _presentedFrame?.Dispose();
                    _presentedFrame = frame;
                    receipt = CreateFrameReceipt(
                        completion,
                        terminal,
                        SkiaPaintDisposition.exact,
                        "new scene crossed the host submission boundary"
                    );
                }
            }
            else
            {
                _replayed++;
                _frameTrace.Record(
                    DorotiFramePhase.replay,
                    _viewId,
                    DorotiFrameClock.Now,
                    completion.InputSequence,
                    completion.SceneSequence,
                    completion.SurfaceGeneration,
                    "fresh native back buffer submitted",
                    resizeTargetGeneration: completion.Descriptor.ResizeTargetGeneration,
                    metricsGeneration: completion.Descriptor.MetricsGeneration,
                    frameworkFrameNumber: completion.Descriptor.FrameworkFrameNumber,
                    causalFrameId: completion.CausalFrameId,
                    contextGeneration: _contextGeneration
                );
                receipt = CreateFrameReceipt(
                    completion,
                    terminal,
                    SkiaPaintDisposition.replay,
                    "retained scene replay crossed the host submission boundary"
                );
            }
        }
        PublishFrameReceipt(receipt);
    }

    public void FailPaint(SkiaPaintCompletion completion, string reason)
    {
        if (_disposed)
        {
            return;
        }

        SkiaFrameReceipt? receipt = null;
        lock (_gate)
        {
            if (!completion.IsNewFrame)
            {
                receipt = CreateFrameReceipt(
                    completion,
                    DorotiFrameTerminal.failed,
                    SkiaPaintDisposition.replay,
                    reason
                );
            }
            else if (
                _rasterizedFrames.Remove(completion.SceneSequence, out var frame)
                && MarkTerminal(
                    frame,
                    DorotiFrameTerminal.failed,
                    reason,
                    completion.SurfaceGeneration
                )
            )
            {
                receipt = CreateFrameReceipt(
                    completion,
                    DorotiFrameTerminal.failed,
                    SkiaPaintDisposition.exact,
                    reason
                );
            }
        }
        PublishFrameReceipt(receipt);
    }

    public void SupersedePaint(SkiaPaintCompletion completion, string reason)
    {
        if (_disposed)
        {
            return;
        }

        SkiaFrameReceipt? receipt = null;
        lock (_gate)
        {
            if (!completion.IsNewFrame)
            {
                receipt = CreateFrameReceipt(
                    completion,
                    DorotiFrameTerminal.superseded,
                    SkiaPaintDisposition.replay,
                    reason
                );
            }
            else if (
                _rasterizedFrames.Remove(completion.SceneSequence, out var frame)
                && MarkTerminal(
                    frame,
                    DorotiFrameTerminal.superseded,
                    reason,
                    completion.SurfaceGeneration
                )
            )
            {
                receipt = CreateFrameReceipt(
                    completion,
                    DorotiFrameTerminal.superseded,
                    SkiaPaintDisposition.superseded,
                    reason
                );
            }
        }
        PublishFrameReceipt(receipt);
    }

    public void DropPaint(SkiaPaintCompletion completion, string reason)
    {
        if (_disposed)
        {
            return;
        }

        SkiaFrameReceipt? receipt = null;
        lock (_gate)
        {
            if (!completion.IsNewFrame)
            {
                receipt = CreateFrameReceipt(
                    completion,
                    DorotiFrameTerminal.dropped,
                    SkiaPaintDisposition.replay,
                    reason
                );
            }
            else if (
                _rasterizedFrames.Remove(completion.SceneSequence, out var frame)
                && MarkTerminal(
                    frame,
                    DorotiFrameTerminal.dropped,
                    reason,
                    completion.SurfaceGeneration
                )
            )
            {
                receipt = CreateFrameReceipt(
                    completion,
                    DorotiFrameTerminal.dropped,
                    SkiaPaintDisposition.exact,
                    reason
                );
            }
        }
        PublishFrameReceipt(receipt);
    }

    public Paragraph Layout(ParagraphRequest request, DorotiUiInvocation invocation)
    {
#if DOROTI_SHAPED_PARAGRAPHS
        return CreateShapedParagraph(request);
#else
        var started = DorotiFrameClock.Now;
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_paintGate)
        {
            var textRuns = NormalizeTextRuns(request);
            var advances = MeasureTextRuns(request, textRuns);
            var naturalWidth = advances.Sum();
            var width = double.IsFinite(request.Width)
                ? Math.Min(request.Width, naturalWidth)
                : naturalWidth;
            var ascent = 0.0;
            var descent = 0.0;
            var placeholders = textRuns.Any(run => run.Placeholder is not null);
            if (placeholders) textRuns = MeasurePlaceholders(request, textRuns);
            var metricRuns =
                textRuns.Count == 0
                    ? new[]
                    {
                        new ParagraphTextRun(
                            request.Text,
                            new TextStyle(
                                fontFamily: request.FontFamily,
                                fontSize: request.FontSize
                            )
                        ),
                    }
                    : textRuns;
            // A placeholder makes only its own line higher. Lines of text share the text's height.
            if (placeholders && textRuns.Any(run => run.Placeholder is null))
                metricRuns = textRuns.Where(run => run.Placeholder is null).ToArray();
            foreach (var run in metricRuns)
            {
                var extent = MeasureTextRunExtent(request, run);
                ascent = Math.Max(ascent, extent.Ascent);
                descent = Math.Max(descent, extent.Descent);
            }
            var paragraph = new Paragraph(
                request.Text,
                width,
                ascent + descent,
                request.FontSize,
                request.MaxLines,
                request.FontFamily,
                request.Color,
                advances,
                textRuns
            )
            {
                NativeAlphabeticBaseline = ascent,
                LayoutTextAlign = request.TextAlign ?? TextAlign.start,
                LayoutTextDirection = request.TextDirection ?? TextDirection.ltr,
                BackgroundExtents = MeasureBackgrounds(request, textRuns),
            };
            paragraph.layout(new ParagraphConstraints(request.Width));
            _paragraphCount++;
            _paragraphMicroseconds += (DorotiFrameClock.Now - started).Ticks / 10;
            return paragraph;
        }
#endif
    }

    public ValueTask<UiImage> DecodeAsync(
        ReadOnlyMemory<byte> bytes,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    ) => DecodeSizedAsync(bytes, static (_, _) => null, false, invocation, cancellationToken);

    public async ValueTask<UiImage> DecodeSizedAsync(
        ReadOnlyMemory<byte> bytes,
        Func<long, long, TargetImageSize?> targetSize,
        bool allowUpscaling,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        using var data = SKData.CreateCopy(bytes.Span);
        using var codec =
            SKCodec.Create(data)
            ?? throw new InvalidDataException("SkiaSharp could not open the image resource.");
        var original = codec.Info;
        var target = ImageDecodeSizing.Resolve(
            original.Width,
            original.Height,
            targetSize(original.Width, original.Height),
            allowUpscaling
        );
        // Run the target-size callback on the calling context. Only pixel work
        // moves off-thread on hosts with threads; Web still benefits from scaled decode.
        return await Task.Run(
                () =>
                {
                    var scale = Math.Min(
                        1,
                        Math.Max(
                            (double)target.Width / original.Width,
                            (double)target.Height / original.Height
                        )
                    );
                    // GetScaledDimensions' float P/Invoke aborts the trimmed .NET 10
                    // WASM runtime. Select JPEG's supported integer eighths without that
                    // call; other unsupported codec scales still fall back to intrinsic pixels.
                    var scaled = OperatingSystem.IsBrowser()
                        ? BrowserDecodeDimensions(codec.EncodedFormat, original.Width, original.Height,
                            target.Width, target.Height)
                        : codec.GetScaledDimensions((float)scale);
                    var info = new SKImageInfo(
                        scaled.Width,
                        scaled.Height,
                        SKColorType.Rgba8888,
                        SKAlphaType.Premul,
                        original.ColorSpace
                    );
                    using var bitmap = DecodePixels(codec, info, original);
                    cancellationToken.ThrowIfCancellationRequested();
                    SKBitmap? resized = null;
                    try
                    {
                        var pixels = bitmap;
                        if (bitmap.Width != target.Width || bitmap.Height != target.Height)
                        {
                            pixels = resized =
                                bitmap.Resize(
                                    new SKSizeI(target.Width, target.Height),
                                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None)
                                )
                                ?? throw new InvalidDataException(
                                    "SkiaSharp could not resize the decoded image."
                                );
                        }

                        pixels.SetImmutable();
                        var handle = new SkiaImageHandle(SKImage.FromBitmap(pixels));
                        return new UiImage(_viewId, target.Width, target.Height, handle.Release)
                        {
                            HostHandle = handle,
                        };
                    }
                    finally
                    {
                        resized?.Dispose();
                    }
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    internal static SKSizeI BrowserDecodeDimensions(SKEncodedImageFormat format,
        int width, int height, int targetWidth, int targetHeight)
    {
        if (width <= 0 || height <= 0 || targetWidth <= 0 || targetHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetWidth));
        if (format == SKEncodedImageFormat.Jpeg)
        {
            // SkJpegCodec/libjpeg-turbo supports n/8, n=1..8. Round UP so
            // the final resize never has to enlarge an undersized decode.
            var numerator = Math.Clamp(Math.Max(
                ((long)targetWidth * 8 + width - 1) / width,
                ((long)targetHeight * 8 + height - 1) / height), 1, 8);
            return new SKSizeI(checked((int)(((long)width * numerator + 7) / 8)),
                checked((int)(((long)height * numerator + 7) / 8)));
        }
        // PNG has no native scaled decode; avoid allocating a target bitmap
        // only to discard it after kInvalidScale. Its final image is still resized.
        if (format == SKEncodedImageFormat.Png) return new SKSizeI(width, height);
        var scale = Math.Min(1, Math.Max((double)targetWidth / width, (double)targetHeight / height));
        return new SKSizeI(Math.Max(1, (int)Math.Ceiling(width * scale)),
            Math.Max(1, (int)Math.Ceiling(height * scale)));
    }

    private static SKBitmap DecodePixels(SKCodec codec, SKImageInfo requested, SKImageInfo original)
    {
        var bitmap = new SKBitmap(requested);
        try
        {
            var result = codec.GetPixels(requested, bitmap.GetPixels());
            if (
                result == SKCodecResult.InvalidScale
                && (requested.Width != original.Width || requested.Height != original.Height)
            )
            {
                bitmap.Dispose();
                var full = new SKImageInfo(
                    original.Width,
                    original.Height,
                    requested.ColorType,
                    requested.AlphaType,
                    requested.ColorSpace
                );
                bitmap = new SKBitmap(full);
                result = codec.GetPixels(full, bitmap.GetPixels());
            }
            if (result is not SKCodecResult.Success and not SKCodecResult.IncompleteInput)
            {
                throw new InvalidDataException(
                    $"SkiaSharp could not decode the image resource: {result}."
                );
            }

            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public ValueTask<UiImage> RasterizeSceneAsync(Scene scene, int width, int height,
        DorotiUiInvocation invocation, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(RasterizeSceneCore(scene, width, height, invocation, cancellationToken));
    }

    public UiImage RasterizeScene(Scene scene, int width, int height, DorotiUiInvocation invocation) =>
        RasterizeSceneCore(scene, width, height, invocation, default);

    private UiImage RasterizeSceneCore(Scene scene, int width, int height,
        DorotiUiInvocation invocation, CancellationToken cancellationToken)
    {
        lock (_paintGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ObjectDisposedException.ThrowIf(scene.debugDisposed, scene);
            cancellationToken.ThrowIfCancellationRequested();
            if (scene.viewId != _viewId)
                throw new DorotiCapabilityException(DorotiCapabilityIds.GraphicsSceneSnapshot, scene.viewId, invocation, "scene owner mismatch");
            if (width <= 0 || height <= 0 || (long)width * height > 64L * 1024 * 1024 / 4)
                throw new ArgumentOutOfRangeException(nameof(width));
            void Validate(IReadOnlyList<SceneCommand> commands, int depth = 0)
            {
                if (depth > 256) throw new InvalidDataException("Scene snapshot nesting exceeds 256.");
                if (RequiresGpuFilterLayers(commands, 0, commands.Count))
                    throw new DorotiCapabilityException(DorotiCapabilityIds.GraphicsSceneSnapshot, _viewId, invocation, "GPU filter snapshots require a renderer-specific async capability");
                foreach (var command in commands)
                {
                    if (command.Operation.IsNative() || command.Operation == SceneOp.texture)
                        throw new DorotiCapabilityException(DorotiCapabilityIds.GraphicsSceneSnapshot, _viewId, invocation, "CPU snapshot cannot capture native views or GPU textures");
                    if (command.HostPayload is SceneRetainedPayload retained) Validate(retained.Commands, depth + 1);
                }
            }
            Validate(scene.Commands);
            using var colorSpace = SKColorSpace.CreateSrgb();
            using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace))
                ?? throw new InvalidOperationException("Cannot allocate scene snapshot storage.");
            surface.Canvas.Clear(SKColors.Transparent);
            var previous = _shadowDeviceScale;
            _shadowDeviceScale = 1;
            try { DrawScene(surface.Canvas, scene.Commands, width, height); }
            finally { _shadowDeviceScale = previous; }
            cancellationToken.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(scene.debugDisposed, scene);
            var handle = new SkiaImageHandle(surface.Snapshot());
            return new UiImage(_viewId, width, height, handle.Release) { HostHandle = handle };
        }
    }

    public ValueTask<UiImage> RasterizeAsync(
        Picture picture,
        int width,
        int height,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ObjectDisposedException.ThrowIf(picture.debugDisposed, picture);
        cancellationToken.ThrowIfCancellationRequested();
        if (width <= 0 || height <= 0 || (long)width * height > int.MaxValue / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        lock (_paintGate)
        {
            // Offscreen pictures have their own storage and never borrow the visible swapchain.
            ObjectDisposedException.ThrowIf(_disposed, this);
            using var colorSpace = SKColorSpace.CreateSrgb();
            using var surface =
                SKSurface.Create(
                    new SKImageInfo(
                        width,
                        height,
                        SKColorType.Rgba8888,
                        SKAlphaType.Premul,
                        colorSpace
                    )
                )
                ?? throw new InvalidOperationException("Skia could not allocate picture storage.");
            surface.Canvas.Clear(SKColors.Transparent);
            var previousScale = _shadowDeviceScale;
            _shadowDeviceScale = 1;
            try
            {
                DrawPicture(surface.Canvas, picture.Commands);
            }
            finally
            {
                _shadowDeviceScale = previousScale;
            }
            surface.Canvas.Flush();
            var handle = new SkiaImageHandle(surface.Snapshot());
            return ValueTask.FromResult(
                new UiImage(_viewId, width, height, handle.Release) { HostHandle = handle }
            );
        }
    }

    public void SetEnabled(bool enabled, DorotiUiInvocation invocation)
    {
        _semanticsEnabled = enabled;
        if (!enabled)
        {
            _semantics.Clear();
            _host.ClearSemantics();
        }
    }

    public void Update(SemanticsUpdate update, DorotiUiInvocation invocation)
    {
        using var allocationProfile = FrameworkWorkProfile.AllocationEnabled
            ? FrameworkWorkProfile.Begin(GetType(), 26) : default;
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_semanticsEnabled)
        {
            return;
        }

        _host.UpdateSemantics(_semantics.Update(update));
    }

    public ValueTask RegisterFontAsync(
        ReadOnlyMemory<byte> bytes,
        string? family,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_paintGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _fallbackFonts.Register(bytes, family);
        }
        return ValueTask.CompletedTask;
    }

    private void InvalidateFontResources()
    {
        lock (_paintGate)
        {
            if (_disposed) return;
            _fontGeneration++;
#if DOROTI_SHAPED_PARAGRAPHS
            ClearPreparedParagraphs();
#endif
            foreach (var resources in _textRenderResources.Values)
            {
                resources.Dispose();
            }

            _textRenderResources.Clear();
            _textRenderOrder.Clear();
            ClearPictureRasterCache();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _fallbackFonts.Changed -= InvalidateFontResources;
        _textures.Dispose();
        _host.SemanticsAction -= HandleSemanticsAction;
        _host.InputReceived -= HandleInput;
        _host.ConfigurationChanged -= HandleConfigurationChanged;
        lock (_paintGate)
        {
            DorotiSkiaImageFilterRenderer.ReleaseContext(
                RuntimeEffectBackend,
                _contextGeneration,
                _runtimeEffectContextOwner
            );
            DorotiSkiaRuntimeEffects.ReleaseContext(
                RuntimeEffectBackend,
                _contextGeneration,
                _runtimeEffectContextOwner
            );
            lock (_gate)
            {
                if (_pendingFrame is { } pending)
                {
                    MarkTerminal(pending, DorotiFrameTerminal.dropped, "renderer disposed");
                }

                foreach (var frame in _rasterizedFrames.Values.ToArray())
                {
                    MarkTerminal(
                        frame,
                        DorotiFrameTerminal.dropped,
                        "renderer disposed before present"
                    );
                }

                _rasterizedFrames.Clear();
                _pendingFrame = null;
                _presentedFrame?.Dispose();
                _presentedFrame = null;
                _invalidate = null;
            }
#if DOROTI_SHAPED_PARAGRAPHS
            ClearPreparedParagraphs();
            _shapingBuffer?.Dispose();
            _shapingBuffer = null;
#endif
            foreach (var resources in _textRenderResources.Values)
            {
                resources.Dispose();
            }

            _textRenderResources.Clear();
            _textRenderOrder.Clear();
            foreach (var filter in _imageFilterResources.Values)
            {
                filter.Dispose();
            }

            _imageFilterResources.Clear();
            ClearPictureRasterCache();
        }
        _semantics.Clear();
        if (_ownsFallbackFonts)
        {
            _fallbackFonts.Dispose();
        }
    }

    private void HandleSemanticsAction(int nodeId, SemanticsAction action, object? arguments)
    {
        if (!_disposed)
        {
            _action?.Invoke(new(_viewId, nodeId, action, arguments));
        }
    }

    private void HandleInput(long sequence, TimeSpan timestamp) =>
        _frameTrace.Record(
            DorotiFramePhase.input,
            _viewId,
            timestamp,
            sequence,
            surfaceGeneration: _host.SurfaceGeneration
        );

    private void HandleConfigurationChanged(PlatformConfiguration configuration)
    {
        lock (_paintGate)
        {
            _backgroundColor = ResolveBackgroundColor(configuration.platformBrightness);
        }

        _host.RequestInvalidate();
    }

    private SKColor ResolveBackgroundColor(Brightness brightness)
    {
        var color =
            brightness == Brightness.dark
                ? _darkBackgroundColor ?? _lightBackgroundColor ?? new UiColor(0xff141218L)
                : _lightBackgroundColor ?? new UiColor(0xfffffbfeL);
        return new SKColor(
            checked((byte)color.red),
            checked((byte)color.green),
            checked((byte)color.blue),
            checked((byte)color.alpha)
        );
    }

    private sealed record SceneFrame(
        long SceneSequence,
        long InputSequence,
        TimeSpan SubmittedAt,
        DorotiFrameDescriptor Descriptor,
        DorotiFrozenScene Scene,
        DorotiFrameTransaction? FrameTransaction
    ) : IDisposable
    {
        public IReadOnlyList<SceneCommand> Commands => Scene.Commands;
        public bool HasLiveTextures { get; } = ContainsTexture(
            Scene.Commands, 0, Scene.CommandCount, includeFrozen: false);
        public void Dispose() => Scene.Dispose();
    }

    private static SkiaFrameReceipt CreateFrameReceipt(
        SkiaPaintCompletion completion,
        DorotiFrameTerminal terminal,
        SkiaPaintDisposition disposition,
        string reason
    ) =>
        new(
            completion.CausalFrameId,
            completion.InputSequence,
            completion.SceneSequence,
            completion.SurfaceGeneration,
            completion.Descriptor,
            terminal,
            DorotiFrameClock.Now,
            completion.IsNewFrame,
            disposition,
            reason
        );

    private void PublishFrameReceipt(SkiaFrameReceipt? receipt)
    {
        if (receipt is not { } value)
        {
            return;
        }

        Interlocked.Increment(ref _causalPaintAttempts);
        FrameReceipt?.Invoke(value);
    }

    private bool MarkTerminal(
        SceneFrame frame,
        DorotiFrameTerminal terminal,
        string reason,
        long? surfaceGeneration = null
    )
    {
        if (!_terminalLedger.TryComplete(frame.SceneSequence, terminal))
        {
            return false;
        }

        frame.FrameTransaction?.TryComplete(terminal, reason);
        if (terminal is not DorotiFrameTerminal.presented and not DorotiFrameTerminal.submitted)
            frame.Dispose();
        var phase = terminal switch
        {
            DorotiFrameTerminal.presented or DorotiFrameTerminal.submitted =>
                DorotiFramePhase.present,
            DorotiFrameTerminal.superseded => DorotiFramePhase.superseded,
            DorotiFrameTerminal.dropped => DorotiFramePhase.dropped,
            _ => DorotiFramePhase.failed,
        };
        switch (terminal)
        {
            case DorotiFrameTerminal.presented:
                _presented++;
                _lastPresentedInputSequence = frame.InputSequence;
                break;
            case DorotiFrameTerminal.submitted:
                _submitted++;
                _lastSubmittedInputSequence = frame.InputSequence;
                break;
            case DorotiFrameTerminal.superseded:
                _superseded++;
                break;
            case DorotiFrameTerminal.dropped:
                _dropped++;
                break;
            case DorotiFrameTerminal.failed:
                _failed++;
                break;
        }
        _frameTrace.Record(
            phase,
            _viewId,
            DorotiFrameClock.Now,
            frame.InputSequence,
            frame.SceneSequence,
            surfaceGeneration ?? _host.SurfaceGeneration,
            reason,
            resizeTargetGeneration: frame.Descriptor.ResizeTargetGeneration,
            metricsGeneration: frame.Descriptor.MetricsGeneration,
            frameworkFrameNumber: frame.Descriptor.FrameworkFrameNumber,
            contextGeneration: _contextGeneration
        );
        return true;
    }

    /// <summary>Replay a planner-produced, balanced raster segment on its render-owner canvas.</summary>
    public void DrawPlatformRasterSegment(
        SKCanvas canvas,
        IReadOnlyList<SceneCommand> commands,
        int pixelWidth,
        int pixelHeight
    )
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(commands);
        lock (_paintGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            DrawScene(canvas, commands, pixelWidth, pixelHeight);
        }
    }

    private void DrawScene(
        SKCanvas canvas,
        IReadOnlyList<SceneCommand> commands,
        int pixelWidth,
        int pixelHeight
    ) => DrawScene(canvas, commands, 0, commands.Count, pixelWidth, pixelHeight);

    private void DrawScene(
        SKCanvas canvas,
        IReadOnlyList<SceneCommand> commands,
        int start,
        int end,
        int pixelWidth,
        int pixelHeight
    )
    {
        var restoreCounts = new Stack<int>();
        if (RequiresGpuFilterLayers(commands, start, end))
        {
            DrawGpuFilterScene(canvas, commands, start, end, pixelWidth, pixelHeight);
            return;
        }
        DrawCommands(commands, start, end);
        if (restoreCounts.Count != 0)
        {
            throw new InvalidDataException(
                $"Doroti Skia scene has {restoreCounts.Count} unclosed scopes."
            );
        }

        void DrawCommands(
            IReadOnlyList<SceneCommand> source,
            int sourceStart = 0,
            int sourceEnd = -1,
            double inheritedBackdropOpacity = 1
        )
        {
            if (sourceEnd < 0)
            {
                sourceEnd = source.Count;
            }

            for (var commandIndex = sourceStart; commandIndex < sourceEnd; commandIndex++)
            {
                var command = source[commandIndex];
                switch (command.Operation)
                {
                    case SceneOp.texture when command.HostPayload is SceneTexturePayload texture:
                        DrawTexture(canvas, texture);
                        break;
                    case SceneOp.picture when command.HostPayload is ScenePicturePayload picture:
                        canvas.Save();
                        canvas.Translate((float)picture.Offset.dx, (float)picture.Offset.dy);
                        DrawPictureLayer(canvas, picture);
                        canvas.Restore();
                        break;
                    case SceneOp.offset when command.HostPayload is SceneOffsetPayload offset:
                        canvas.Save();
                        canvas.Translate((float)offset.Dx, (float)offset.Dy);
                        restoreCounts.Push(1);
                        break;
                    case SceneOp.clipRect when command.HostPayload is SceneClipRectPayload clip:
                        canvas.Save();
                        restoreCounts.Push(1);
                        if (clip.Behavior != Clip.none)
                        {
                            canvas.ClipRect(
                                ToRect(clip.Rect),
                                SKClipOperation.Intersect,
                                clip.Behavior != Clip.hardEdge
                            );
                        }

                        break;
                    case SceneOp.clipRRect when command.HostPayload is SceneClipRRectPayload clip:
                        canvas.Save();
                        restoreCounts.Push(1);
                        using (var path = ToPath(clip.RRect))
                        {
                            canvas.ClipPath(path, SKClipOperation.Intersect, true);
                        }

                        break;
                    case SceneOp.clipRSuperellipse
                        when command.HostPayload is SceneClipRSuperellipsePayload clip:
                        canvas.Save();
                        restoreCounts.Push(1);
                        using (var path = SkiaRSuperellipsePath.Create(clip.RSuperellipse))
                        {
                            canvas.ClipPath(path, SKClipOperation.Intersect, true);
                        }

                        break;
                    case SceneOp.clipPath when command.HostPayload is SceneClipPathPayload clip:
                        canvas.Save();
                        restoreCounts.Push(1);
                        using (var path = ToPath(clip.Path))
                        {
                            canvas.ClipPath(path, SKClipOperation.Intersect, true);
                        }

                        break;
                    case SceneOp.transform when command.HostPayload is SceneTransformPayload transform:
                        canvas.Save();
                        restoreCounts.Push(1);
                        Concat(canvas, transform.Matrix4);
                        break;
                    case SceneOp.opacity when command.HostPayload is SceneOpacityPayload opacity:
                        var opacityPop = FindMatchingPop(source, commandIndex, sourceEnd);
                        if (CanInheritBackdropOpacity(source, commandIndex + 1, opacityPop))
                        {
                            canvas.Save();
                            try
                            {
                                canvas.Translate((float)opacity.Offset.dx, (float)opacity.Offset.dy);
                                DrawCommands(source, commandIndex + 1, opacityPop,
                                    inheritedBackdropOpacity * opacity.Opacity);
                            }
                            finally
                            {
                                canvas.Restore();
                            }
                            commandIndex = opacityPop;
                            break;
                        }
                        using (
                            var paint = new SKPaint
                            {
                                Color = SKColors.White.WithAlpha(
                                    (byte)Math.Clamp(Math.Round(opacity.Opacity * 255), 0, 255)
                                ),
                            }
                        )
                        {
                            canvas.SaveLayer(paint);
                        }

                        restoreCounts.Push(1);
                        canvas.Translate((float)opacity.Offset.dx, (float)opacity.Offset.dy);
                        break;
                    case SceneOp.colorFilter when command.HostPayload is SceneColorFilterPayload color:
                        using (var filter = ToColorFilter(color.Filter))
                        using (var paint = new SKPaint { ColorFilter = filter })
                        {
                            if (color.Filter is { Kind: ColorFilterKind.mode, BlendMode: BlendMode.srcATop }
                                && TrySaveBoundedTint(canvas, paint, source, commandIndex, sourceEnd))
                            {
                                restoreCounts.Push(2);
                            }
                            else
                            {
                                canvas.SaveLayer(paint);
                                restoreCounts.Push(1);
                            }
                        }
                        break;
                    case SceneOp.shaderMask when command.HostPayload is SceneShaderMaskPayload mask:
                    {
                        // A shader mask is a source drawn into the alpha of its already-rendered
                        // child. Supplying the shader paint to SaveLayer instead applies srcIn
                        // against the scene behind the child and can fill the entire mask bounds.
                        var matchingPop = FindMatchingPop(source, commandIndex, sourceEnd);
                        var bounds = ToRect(mask.MaskRect);
                        canvas.SaveLayer(bounds, null);
                        DrawCommands(source, commandIndex + 1, matchingPop);
                        using (var shader = ToShader(mask.Shader))
                        using (
                            var paint = new SKPaint
                            {
                                Shader = shader,
                                BlendMode = ToBlend(mask.BlendMode),
                                IsAntialias = true,
                                IsDither = mask.Shader is GradientShaderSnapshot,
                            }
                        )
                        {
                            canvas.DrawRect(bounds, paint);
                        }

                        canvas.Restore();
                        commandIndex = matchingPop;
                        break;
                    }
                    case SceneOp.imageFilter
                        when command.HostPayload is SceneImageFilterPayload image
                            && image.Filter.Shader is FragmentShaderSnapshot fragment:
                    {
                        var matchingPop = FindMatchingPop(source, commandIndex, sourceEnd);
                        var offset = new SKPoint((float)image.Offset.dx, (float)image.Offset.dy);
                        var bounds = image.Bounds is { } explicitBounds
                            ? ToRect(explicitBounds)
                            : new SKRect(
                                canvas.LocalClipBounds.Left - offset.X,
                                canvas.LocalClipBounds.Top - offset.Y,
                                canvas.LocalClipBounds.Right - offset.X,
                                canvas.LocalClipBounds.Bottom - offset.Y
                            );
                        var rendered = DorotiSkiaImageFilterRenderer.Draw(
                            canvas,
                            pixelWidth,
                            pixelHeight,
                            fragment,
                            bounds,
                            offset,
                            ToSamplingOptions(image.Filter.FilterQuality),
                            CreateImageShader,
                            (inputCanvas, inputWidth, inputHeight) =>
                                DrawScene(
                                    inputCanvas,
                                    source,
                                    commandIndex + 1,
                                    matchingPop,
                                    inputWidth,
                                    inputHeight
                                ),
                            RuntimeEffectBackend,
                            _contextGeneration,
                            ContainsTexture(source, commandIndex + 1, matchingPop)
                                ? null
                                : image.CacheKey,
                            image.CacheGeneration,
                            out var cacheHit,
                            _runtimeEffectContextOwner
                        );
                        if (rendered && !cacheHit)
                        {
                            Interlocked.Increment(ref _shaderImageFiltersRendered);
                        }

                        commandIndex = matchingPop;
                        break;
                    }
                    case SceneOp.imageFilter when command.HostPayload is SceneImageFilterPayload image:
                        canvas.Save();
                        var imageRestoreCount = 1;
                        if (
                            image.Filter.Matrix4 is not null
                            && image.Filter.Outer is null
                            && image.Filter.Inner is null
                            && image.Filter.ColorFilter is null
                            && image.Filter.Shader is null
                        )
                        {
                            // Doroti retains vector scene commands, so replay a pure matrix image filter as
                            // an equivalent scene transform. An unbounded GPU SaveLayer + matrix filter can
                            // produce an empty texture while Android is animating stretch overscroll.
                            Concat(canvas, image.Filter.Matrix4);
                        }
                        else
                        {
                            using var paint = FilterPaint(image.Filter);
                            canvas.SaveLayer(paint);
                            imageRestoreCount++;
                        }
                        canvas.Translate((float)image.Offset.dx, (float)image.Offset.dy);
                        restoreCounts.Push(imageRestoreCount);
                        break;
                    case SceneOp.backdropFilter
                        when command.HostPayload is SceneBackdropFilterPayload backdrop:
                        using (var paint = new SKPaint
                        {
                            BlendMode = ToBlend(backdrop.BlendMode),
                            Color = SKColors.White.WithAlpha(
                                (byte)Math.Clamp(Math.Round(inheritedBackdropOpacity * 255), 0, 255))
                        })
                        {
                            var restoreCount = 1;
                            if (backdrop.Filter.Bounds is { } clipBounds)
                            {
                                canvas.Save();
                                canvas.ClipRect(
                                    ToRect(clipBounds),
                                    SKClipOperation.Intersect,
                                    true
                                );
                                restoreCount++;
                            }
                            var layer = new SKCanvasSaveLayerRec
                            {
                                Backdrop = GetImageFilter(backdrop.Filter),
                                Bounds = backdrop.Filter.Bounds is { } bounds
                                    ? ToRect(bounds)
                                    : null,
                                Paint = paint,
                            };
                            canvas.SaveLayer(layer);
                            var backdropPop = FindMatchingPop(source, commandIndex, sourceEnd);
                            try
                            {
                                DrawCommands(source, commandIndex + 1, backdropPop);
                            }
                            finally
                            {
                                for (var count = 0; count < restoreCount; count++)
                                    canvas.Restore();
                            }
                            commandIndex = backdropPop;
                        }
                        break;
                    case SceneOp.retained when command.HostPayload is SceneRetainedPayload retained:
                        DrawCommands(retained.Commands, inheritedBackdropOpacity: inheritedBackdropOpacity);
                        break;
                    case SceneOp.platformView:
                    case SceneOp.inputShield:
                        throw new DorotiCapabilityException(
                            DorotiCapabilityIds.PlatformViews,
                            null,
                            DorotiUiInvocation.Managed("SkiaSceneRenderer.DrawScene"),
                            "Native and shield commands require a host composition plan before raster replay."
                        );
                    case SceneOp.pop when restoreCounts.Count > 0:
                        for (var count = restoreCounts.Pop(); count > 0; count--)
                        {
                            canvas.Restore();
                        }

                        break;
                    default:
                        throw new NotSupportedException(
                            $"Doroti scene operation '{command.Operation}' has no Skia GPU mapping."
                        );
                }
            }
        }
    }

    private static int FindMatchingPop(IReadOnlyList<SceneCommand> source, int scopeStart, int end)
    {
        var depth = 1;
        for (var index = scopeStart + 1; index < end; index++)
        {
            if (source[index].Operation.OpensScope())
            {
                depth++;
            }
            else if (source[index].Operation == SceneOp.pop && --depth == 0)
            {
                return index;
            }
        }
        throw new InvalidDataException(
            $"Doroti scene image-filter scope at command {scopeStart} has no matching pop."
        );
    }

    private void DrawPicture(SKCanvas canvas, IReadOnlyList<CanvasCommand> commands)
    {
        using var costProfile = FrameworkWorkCounters.Enabled
            ? FrameworkWorkProfile.Begin(typeof(SkiaSceneRenderer), 21)
            : default;
        foreach (var command in commands)
        {
            switch (command.Operation)
            {
                case CanvasOp.save:
                    canvas.Save();
                    break;
                case CanvasOp.saveLayer when command.HostPayload is CanvasSaveLayerPayload layer:
                    using (var paint = ToPaint(layer.Paint))
                    {
                        if (layer.Bounds is { } bounds)
                        {
                            canvas.SaveLayer(ToRect(bounds), paint);
                        }
                        else
                        {
                            canvas.SaveLayer(paint);
                        }
                    }
                    break;
                case CanvasOp.restore:
                    canvas.Restore();
                    break;
                case CanvasOp.translate when command.HostPayload is CanvasTranslatePayload move:
                    canvas.Translate((float)move.Dx, (float)move.Dy);
                    break;
                case CanvasOp.scale when command.HostPayload is CanvasScalePayload scale:
                    canvas.Scale((float)scale.Sx, (float)scale.Sy);
                    break;
                case CanvasOp.rotate when command.HostPayload is CanvasRotatePayload rotate:
                    canvas.RotateRadians((float)rotate.Radians);
                    break;
                case CanvasOp.skew when command.HostPayload is CanvasSkewPayload skew:
                    canvas.Skew((float)skew.Sx, (float)skew.Sy);
                    break;
                case CanvasOp.transform when command.HostPayload is CanvasTransformPayload transform:
                    Concat(canvas, transform.Matrix4);
                    break;
                case CanvasOp.clipRect when command.HostPayload is CanvasClipRectPayload clip:
                    canvas.ClipRect(
                        ToRect(clip.Rect),
                        clip.ClipOp == ClipOp.difference
                            ? SKClipOperation.Difference
                            : SKClipOperation.Intersect,
                        clip.DoAntiAlias
                    );
                    break;
                case CanvasOp.clipRRect when command.HostPayload is CanvasClipRRectPayload clip:
                    using (var path = ToPath(clip.RRect))
                    {
                        canvas.ClipPath(path, SKClipOperation.Intersect, clip.DoAntiAlias);
                    }
                    break;
                case CanvasOp.clipRSuperellipse
                    when command.HostPayload is CanvasClipRSuperellipsePayload clip:
                    using (var path = SkiaRSuperellipsePath.Create(clip.RSuperellipse))
                    {
                        canvas.ClipPath(path, SKClipOperation.Intersect, clip.DoAntiAlias);
                    }
                    break;
                case CanvasOp.clipPath when command.HostPayload is CanvasClipPathPayload clip:
                    using (var path = ToPath(clip.Path))
                    {
                        canvas.ClipPath(path, SKClipOperation.Intersect, clip.DoAntiAlias);
                    }
                    break;
                case CanvasOp.drawRect when command.HostPayload is CanvasRectPayload draw:
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawRect(ToRect(draw.Rect), paint);
                    }
                    break;
                case CanvasOp.drawRRect when command.HostPayload is CanvasRRectPayload draw:
                    DrawRRect(canvas, draw);
                    break;
                case CanvasOp.drawDRRect when command.HostPayload is CanvasDRRectPayload draw:
                    DrawDRRect(canvas, draw);
                    break;
                case CanvasOp.drawRSuperellipse
                    when command.HostPayload is CanvasRSuperellipsePayload draw:
                    using (var path = SkiaRSuperellipsePath.Create(draw.RSuperellipse))
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawPath(path, paint);
                    }
                    break;
                case CanvasOp.drawPath when command.HostPayload is CanvasPathPayload draw:
                    using (var path = ToPath(draw.Path))
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawPath(path, paint);
                    }
                    break;
                case CanvasOp.drawPaint when command.HostPayload is PaintSnapshot draw:
                    using (var paint = ToPaint(draw))
                    {
                        canvas.DrawPaint(paint);
                    }
                    break;
                case CanvasOp.drawCircle when command.HostPayload is CanvasCirclePayload draw:
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawCircle(
                            (float)draw.Center.dx,
                            (float)draw.Center.dy,
                            (float)draw.Radius,
                            paint
                        );
                    }
                    break;
                case CanvasOp.drawOval when command.HostPayload is CanvasOvalPayload draw:
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawOval(ToRect(draw.Rect), paint);
                    }
                    break;
                case CanvasOp.drawLine when command.HostPayload is CanvasLinePayload draw:
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawLine(
                            (float)draw.Start.dx,
                            (float)draw.Start.dy,
                            (float)draw.End.dx,
                            (float)draw.End.dy,
                            paint
                        );
                    }
                    break;
                case CanvasOp.drawPoints
                or CanvasOp.drawRawPoints when command.HostPayload is CanvasPointsPayload draw:
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawPoints(
                            ToPointMode(draw.PointMode),
                            draw.Points.Select(ToPoint).ToArray(),
                            paint
                        );
                    }

                    break;
                case CanvasOp.drawArc when command.HostPayload is CanvasArcPayload draw:
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawArc(
                            ToRect(draw.Rect),
                            (float)(draw.StartAngle * 180 / Math.PI),
                            (float)(draw.SweepAngle * 180 / Math.PI),
                            draw.UseCenter,
                            paint
                        );
                    }
                    break;
                case CanvasOp.drawColor when command.HostPayload is CanvasColorPayload draw:
                    canvas.DrawColor(ToColor(draw.Color), ToBlend(draw.BlendMode));
                    break;
                case CanvasOp.drawParagraph when command.HostPayload is CanvasParagraphPayload draw:
                    DrawParagraphText(canvas, draw);
                    break;
                case CanvasOp.drawImageRect
                or CanvasOp.drawImage
                    when command.HostPayload is CanvasImagePayload draw
                        && draw.Image.HostHandle is SkiaImageHandle handle:
                    using (var paint = ToPaint(draw.Paint))
                    {
                        canvas.DrawImage(
                            handle.Image,
                            ToRect(draw.Source),
                            ToRect(draw.Destination),
                            ToSamplingOptions(draw.Paint.FilterQuality),
                            paint
                        );
                    }

                    break;
                case CanvasOp.drawImageNine
                    when command.HostPayload is CanvasImageNinePayload draw
                        && draw.Image.HostHandle is SkiaImageHandle handle:
                    DrawImageNine(canvas, handle.Image, draw);
                    break;
                case CanvasOp.drawShadow when command.HostPayload is CanvasShadowPayload draw:
                    DrawShadow(canvas, draw);
                    break;
                default:
                    throw new NotSupportedException(
                        $"Doroti canvas operation '{command.Operation}' has no Skia GPU mapping."
                    );
            }
        }
    }

    private void DrawImageNine(SKCanvas canvas, SKImage image, CanvasImageNinePayload draw)
    {
        using var paint = ToPaint(draw.Paint);
        var center = SKRectI.Round(ToRect(draw.Center));
        // Skia stretches the whole image when the center is not inside it.
        // SkiaSharp throws instead, which would fail the frame.
        if (!new SKRectI(0, 0, image.Width, image.Height).Contains(center))
        {
            canvas.DrawImage(image, ToRect(draw.Destination), ToSamplingOptions(draw.Paint.FilterQuality), paint);
            return;
        }
        canvas.DrawImageNinePatch(
            image,
            center,
            ToRect(draw.Destination),
            draw.Paint.FilterQuality == FilterQuality.none ? SKFilterMode.Nearest : SKFilterMode.Linear,
            paint
        );
    }

    private void DrawPictureLayer(SKCanvas canvas, ScenePicturePayload payload)
    {
        var commands = payload.Commands;
        if (!_enablePictureRasterCache)
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }

        // Frozen submissions copy command arrays, but retain recording identity.
        var cacheKey = payload.SnapshotIdentity;
        if (
            payload.WillChangeHint
            || payload.CanvasBounds is not { } canvasBounds
            || !canvasBounds.IsFinite
            || canvasBounds.isEmpty
            || (
                !payload.IsComplexHint
                && commands.Count < PictureRasterComplexityThreshold
                && !HasDownscaledImage(canvas, commands)
            )
            || !SkiaGpuSurfaces.IsGpu(canvas)
            || !PictureCanCompositeOverBackground(commands)
            || PaintsOutsideBounds(commands)
        )
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }

        var transform = canvas.TotalMatrix;
        // Perspective changes the sampling geometry; it is not translation-only
        // reuse and must go through the ordinary draw path.
        if (transform.Persp0 != 0 || transform.Persp1 != 0 || transform.Persp2 != 1)
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }
        var mappedBounds = transform.MapRect(ToRect(canvasBounds));
        var rasterExtent = PictureRasterExtent(transform, ToRect(canvasBounds));
        if (!IsFinite(mappedBounds) || mappedBounds.Width <= 0 || mappedBounds.Height <= 0)
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }

        if (
            mappedBounds.Width > MaxCacheablePicturePixels
            || mappedBounds.Height > MaxCacheablePicturePixels
        )
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }

        // Keep the original device-pixel phase when switching from direct draw
        // to an image. Removing the fractional origin changes glyph hinting;
        // drawing that image back at a fractional position changes sampling too.
        var rasterLeft = MathF.Floor(mappedBounds.Left);
        var rasterTop = MathF.Floor(mappedBounds.Top);
        var phaseX = mappedBounds.Left - rasterLeft;
        var phaseY = mappedBounds.Top - rasterTop;
        // Use the untranslated extent to avoid cancellation in float endpoints.
        var width = checked((int)Math.Ceiling(rasterExtent.Width + phaseX));
        var height = checked((int)Math.Ceiling(rasterExtent.Height + phaseY));
        var pixels = (long)width * height;
        // Keep one large picture from displacing the entire smaller working set.
        // Desktop's 16M-pixel budget preserves the existing 4M per-picture cap.
        if (
            pixels <= 0
            || pixels > Math.Min(MaxCacheablePicturePixels, _maxPictureRasterPixels / 4)
        )
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }

        // Font rasterization also depends on the destination surface policy.
        // In particular, device-independent fonts must not switch to hinted
        // glyphs merely because a picture was promoted to an offscreen image.
        using var surfaceProperties = canvas.Surface?.SurfaceProperties;
        var signature = PictureRasterTransform.From(
            transform,
            phaseX,
            phaseY,
            surfaceProperties?.Flags ?? SKSurfacePropsFlags.None,
            surfaceProperties?.PixelGeometry ?? SKPixelGeometry.Unknown
        );
        if (_pictureRasterCache.TryGetValue(cacheKey, out var cached))
        {
            if (
                cached.Recording?.IsDiscarded != true
                && cached.Width == width
                && cached.Height == height
                && cached.Transform == signature
            )
            {
                cached.LastUsedSequence = ++_pictureRasterUseSequence;
                cached.LastUsedFrame = _rasterFrame;
                DrawRasterImage(canvas, cached.Image, rasterLeft, rasterTop);
                Interlocked.Increment(ref _pictureRasterCacheHits);
                return;
            }
            RemovePictureRaster(cacheKey, cached);
        }

        if (_deferPictureRasterPromotions)
        {
            RemovePictureWarmup(cacheKey);
            DrawRetainedPicture(canvas, payload);
            return;
        }

        if (!_pictureRasterWarmups.TryGetValue(cacheKey, out var warmup))
        {
            if (_pictureRasterWarmups.Count >= MaxPictureRasterWarmups)
            {
                RemovePictureWarmup(_pictureRasterWarmupOrder.First!.Value);
            }

            warmup = new PictureRasterWarmup(_pictureRasterWarmupOrder.AddLast(cacheKey));
            _pictureRasterWarmups.Add(cacheKey, warmup);
        }
        else
        {
            _pictureRasterWarmupOrder.Remove(warmup.Node);
            _pictureRasterWarmupOrder.AddLast(warmup.Node);
        }
        // A moving subpixel phase cannot reuse this raster. Wait until it is
        // stable instead of promoting a new image on every animation tick.
        warmup.Uses =
            warmup.Transform == signature
                ? Math.Min(PictureRasterWarmupFrames, warmup.Uses + 1)
                : 1;
        warmup.Transform = signature;
        warmup.LastFrame = _rasterFrame;
        // Never spend several synchronous surface/replay/flush/snapshot costs
        // in one frame. A single promotion is non-preemptible; record its real
        // duration and render every deferred picture through normal replay.
        if (
            warmup.Uses < PictureRasterWarmupFrames
            || _framePromotions >= 2
            || _framePromotionPixels + pixels > MaxCacheablePicturePixels
            || _framePromotionMicroseconds >= PromotionBudgetMicroseconds
            || pixels > _maxPictureRasterPixels
        )
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }

        // Reserve before allocating the offscreen surface. Native draw/recording
        // retains its own image references; dropping our cache ref does not free
        // a texture still used by a submitted recording.
        if (!TrimPictureRasterCache(pixels, 1))
        {
            DrawRetainedPicture(canvas, payload);
            return;
        }
        var promotionStarted = DorotiFrameClock.Now;
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface =
            SkiaGpuSurfaces.CreateCompatible(canvas, info, surfaceProperties)
            ?? throw new InvalidOperationException(
                $"Doroti picture raster cache could not allocate a {width}x{height} GPU surface."
            );
        var rasterCanvas = surface.Canvas;
        rasterCanvas.Clear(SKColors.Transparent);
        rasterCanvas.Save();
        rasterCanvas.Translate(-rasterLeft, -rasterTop);
        var matrix = canvas.TotalMatrix;
        rasterCanvas.Concat(in matrix);
        DrawRetainedPicture(rasterCanvas, payload);
        rasterCanvas.Restore();
        rasterCanvas.Flush();
        var image =
            surface.Snapshot()
            ?? throw new InvalidOperationException(
                "Doroti picture raster cache could not snapshot its GPU surface."
            );
        cached = new(
            image,
            width,
            height,
            signature,
            ++_pictureRasterUseSequence,
            SkiaGpuSurfaces.RecordingFor(canvas)
        )
        {
            LastUsedFrame = _rasterFrame,
        };
        _pictureRasterCache.Add(cacheKey, cached);
        Interlocked.Increment(ref _pictureRasterCacheEntries);
        _pictureRasterPixels += cached.Pixels;
        RemovePictureWarmup(cacheKey);
        DrawRasterImage(canvas, image, rasterLeft, rasterTop);
        TrimPictureRasterCache();
        Interlocked.Increment(ref _pictureRasterCacheMisses);
        var promotionMicroseconds = (DorotiFrameClock.Now - promotionStarted).Ticks / 10;
        _promotionMicroseconds += promotionMicroseconds;
        _promotionMaximumMicroseconds = Math.Max(
            _promotionMaximumMicroseconds,
            promotionMicroseconds
        );
        _framePromotions++;
        _framePromotionPixels += pixels;
        _framePromotionMicroseconds += promotionMicroseconds;
    }

    private void BeginPictureRasterFrame()
    {
        _deferPictureRasterPromotions = DeferPictureRasterPromotionsDuringScroll
            && _frameTrace.HasActiveScrollActivity;
        _rasterFrame++;
        _framePromotions = 0;
        _framePromotionPixels = 0;
        _framePromotionMicroseconds = 0;
        while (
            _pictureRasterWarmupOrder.First is { } first
            && _rasterFrame - _pictureRasterWarmups[first.Value].LastFrame
                >= PictureWarmupLifetimeFrames
        )
        {
            RemovePictureWarmup(first.Value);
        }
    }

    private void RemovePictureWarmup(long key)
    {
        if (_pictureRasterWarmups.Remove(key, out var warmup))
        {
            _pictureRasterWarmupOrder.Remove(warmup.Node);
        }
    }

    private sealed class PictureRasterWarmup(LinkedListNode<long> node)
    {
        internal LinkedListNode<long> Node { get; } = node;
        internal int Uses;
        internal PictureRasterTransform? Transform;
        internal long LastFrame;
    }

    private static void DrawRasterImage(SKCanvas canvas, SKImage image, float left, float top)
    {
        canvas.Save();
        canvas.ResetMatrix();
        canvas.DrawImage(image, left, top, SKSamplingOptions.Default);
        canvas.Restore();
    }

    private static bool HasDownscaledImage(SKCanvas canvas, IReadOnlyList<CanvasCommand> commands)
    {
        // Only short, otherwise cheap pictures reach this heuristic. Compare the
        // sampled source with physical edge lengths, including picture-local scale.
        if (!commands.Any(static command => command.HostPayload is CanvasImagePayload)) return false;
        var matrix = canvas.TotalMatrix;
        Span<SKMatrix> saved = stackalloc SKMatrix[PictureRasterComplexityThreshold];
        var depth = 0;
        foreach (var command in commands)
        {
            switch (command.Operation)
            {
                case CanvasOp.save or CanvasOp.saveLayer:
                    saved[depth++] = matrix;
                    break;
                case CanvasOp.restore:
                    if (depth == 0) return false;
                    matrix = saved[--depth];
                    break;
                case CanvasOp.drawImage or CanvasOp.drawImageRect when command.HostPayload is CanvasImagePayload image:
                    if (IsDownscaledImage(matrix, image.Source, image.Destination)) return true;
                    break;
                default:
                    if (command.Operation.Kind() == CanvasOpKind.Transform)
                        matrix = SKMatrix.Concat(matrix, ToMatrix(command));
                    break;
            }
        }
        return false;
    }

    private static SKMatrix ToMatrix(CanvasCommand transform) => transform.HostPayload switch
    {
        CanvasTranslatePayload move => SKMatrix.CreateTranslation((float)move.Dx, (float)move.Dy),
        CanvasScalePayload scale => SKMatrix.CreateScale((float)scale.Sx, (float)scale.Sy),
        CanvasRotatePayload rotate => SKMatrix.CreateRotation((float)rotate.Radians),
        CanvasSkewPayload skew => SKMatrix.CreateSkew((float)skew.Sx, (float)skew.Sy),
        CanvasTransformPayload matrix => ToMatrix(matrix.Matrix4),
        _ => throw new InvalidDataException($"Canvas operation '{transform.Operation}' is not a transform."),
    };

    internal static bool IsDownscaledImage(SKMatrix matrix, Rect source, Rect destination)
    {
        if (matrix.Persp0 != 0 || matrix.Persp1 != 0 || matrix.Persp2 != 1) return false;
        var width = destination.width * double.Hypot(matrix.ScaleX, matrix.SkewY);
        var height = destination.height * double.Hypot(matrix.SkewX, matrix.ScaleY);
        return width > 0 && height > 0 && double.IsFinite(width) && double.IsFinite(height)
            && (source.width > 2 * width || source.height > 2 * height);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        object,
        PictureCompositePolicy
    > PictureCompositePolicies = new();

    private static bool PictureCanCompositeOverBackground(IReadOnlyList<CanvasCommand> commands) =>
        PictureCompositePolicies
            .GetValue(
                commands,
                static key =>
                    new(
                        ((IReadOnlyList<CanvasCommand>)key).All(static command =>
                            command.HostPayload switch
                            {
                                CanvasColorPayload color => color.BlendMode == BlendMode.srcOver,
                                PaintSnapshot paint => paint.BlendMode == BlendMode.srcOver,
                                CanvasSaveLayerPayload layer => layer.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasPathPayload draw => draw.Paint.BlendMode == BlendMode.srcOver,
                                CanvasRectPayload draw => draw.Paint.BlendMode == BlendMode.srcOver,
                                CanvasRRectPayload draw => draw.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasRSuperellipsePayload draw => draw.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasDRRectPayload draw => draw.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasImagePayload draw => draw.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasImageNinePayload draw => draw.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasCirclePayload draw => draw.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasLinePayload draw => draw.Paint.BlendMode == BlendMode.srcOver,
                                CanvasPointsPayload draw => draw.Paint.BlendMode
                                    == BlendMode.srcOver,
                                CanvasOvalPayload draw => draw.Paint.BlendMode == BlendMode.srcOver,
                                CanvasArcPayload draw => draw.Paint.BlendMode == BlendMode.srcOver,
                                CanvasParagraphPayload text => (text.Backgrounds ?? []).Concat(text.Foregrounds ?? [])
                                    .All(paint => paint is null || paint.BlendMode == BlendMode.srcOver),
                                _ => true,
                            }
                        )
                    )
            )
            .CanComposite;

    // A picture cache is drawn with srcOver onto the existing destination. A
    // clear/src/destination-dependent operation cannot be flattened against
    // transparent pixels first. Replay those pictures against the real target.
    private sealed record PictureCompositePolicy(bool CanComposite);

    private static SKSize PictureRasterExtent(SKMatrix matrix, SKRect bounds)
    {
        matrix.TransX = 0;
        matrix.TransY = 0;
        var mapped = matrix.MapRect(bounds);
        return new SKSize(mapped.Width, mapped.Height);
    }

    private bool TrimPictureRasterCache(long incomingPixels = 0, int incomingEntries = 0)
    {
        while (
            _pictureRasterCache.Count + incomingEntries > MaxPictureRasterCacheEntries
            || _pictureRasterPixels + incomingPixels > _maxPictureRasterPixels
        )
        {
            // A frame can draw more pictures than the cache holds. Frame numbers
            // tie in that case, and Dictionary reuses removed slots: MinBy could
            // select the newly inserted image and dispose it before its draw.
            // Order every access, including accesses within the same frame.
            if (_pictureRasterCache.Count == 0)
            {
                break;
            }
            var oldest = _pictureRasterCache.MinBy(pair => pair.Value.LastUsedSequence);

            // Preserve the current frame's working set. If it fills the budget,
            // render a miss normally instead of churning images within a frame.
            if (incomingEntries != 0 && oldest.Value.LastUsedFrame == _rasterFrame)
                return false;
            RemovePictureRaster(oldest.Key, oldest.Value);
        }
        return true;
    }

    private void RemovePictureRaster(long cacheKey, PictureRasterCacheEntry cached)
    {
        _pictureRasterCache.Remove(cacheKey);
        Interlocked.Decrement(ref _pictureRasterCacheEntries);
        _pictureRasterPixels -= cached.Pixels;
        cached.Image.Dispose();
    }

    private void ClearPictureRasterCache()
    {
        ClearPictureCommandCache();
        foreach (var cached in _pictureRasterCache.Values)
        {
            cached.Image.Dispose();
        }

        _pictureRasterCache.Clear();
        _pictureRasterWarmups.Clear();
        _pictureRasterWarmupOrder.Clear();
        _pictureRasterPixels = 0;
        Interlocked.Exchange(ref _pictureRasterCacheEntries, 0);
    }

    private readonly record struct PictureRasterTransform(
        float ScaleX,
        float SkewX,
        float SkewY,
        float ScaleY,
        float Persp0,
        float Persp1,
        float Persp2,
        float PhaseX,
        float PhaseY,
        SKSurfacePropsFlags SurfaceFlags,
        SKPixelGeometry PixelGeometry
    )
    {
        internal static PictureRasterTransform From(
            SKMatrix matrix,
            float phaseX,
            float phaseY,
            SKSurfacePropsFlags surfaceFlags,
            SKPixelGeometry pixelGeometry
        ) =>
            new(
                matrix.ScaleX,
                matrix.SkewX,
                matrix.SkewY,
                matrix.ScaleY,
                matrix.Persp0,
                matrix.Persp1,
                matrix.Persp2,
                phaseX,
                phaseY,
                surfaceFlags,
                pixelGeometry
            );
    }

    private sealed class PictureRasterCacheEntry(
        SKImage image,
        int width,
        int height,
        PictureRasterTransform transform,
        long lastUsedSequence,
        SkiaGpuSurfaces.Recording? recording
    )
    {
        internal SkiaGpuSurfaces.Recording? Recording { get; } = recording;
        internal SKImage Image { get; } = image;
        internal int Width { get; } = width;
        internal int Height { get; } = height;
        internal PictureRasterTransform Transform { get; } = transform;
        internal long LastUsedSequence { get; set; } = lastUsedSequence;
        internal long LastUsedFrame { get; set; }
        internal long Pixels => (long)Width * Height;
    }

    private TextRenderResources GetTextRenderResources(
        string? fontFamily,
        float fontSize,
        SKColor color,
        TextStyle? style = null
    )
    {
        var key = new TextRenderKey(
            fontFamily ?? string.Empty,
            fontSize,
            color,
            style?.fontWeight?.value ?? 400,
            style?.fontStyle == FontStyle.italic,
            (float)(style?.letterSpacing ?? 0),
            (float)(style?.wordSpacing ?? 0),
            style?.fontFamilyFallback is { Count: > 0 } fallbackFamilies
                ? System.Text.Json.JsonSerializer.Serialize(fallbackFamilies,
                    SkiaRenderingJsonContext.Default.IReadOnlyListString)
                : "[]",
            SkiaFontVariations.Key(style?.fontVariations)
        );
        if (_textRenderResources.TryGetValue(key, out var resources))
        {
            _textCacheHits++;
            _textRenderOrder.Remove(resources.Node!);
            _textRenderOrder.AddLast(resources.Node!);
            return resources;
        }

        // All callers hold _paintGate and finish using a resource before the
        // next lookup. SKCanvas draw copies paint/font and retains native glyph
        // data for pictures/recordings; no managed resource escapes this scope.
        while (_textRenderResources.Count >= MaxTextRenderEntries)
        {
            var oldest = _textRenderOrder.First!;
            var retired = _textRenderResources[oldest.Value];
            _textRenderResources.Remove(oldest.Value);
            _textRenderOrder.RemoveFirst();
            retired.Dispose();
            _textCacheEvictions++;
        }
        _textCacheMisses++;
        resources = new TextRenderResources(
            fontFamily,
            fontSize,
            color,
            _fallbackFonts,
            key,
            style?.fontFamilyFallback,
            style?.fontVariations
        );
        resources.Node = _textRenderOrder.AddLast(key);
        _textRenderResources.Add(key, resources);
        return resources;
    }

    private static IReadOnlyList<ParagraphTextRun> NormalizeTextRuns(ParagraphRequest request)
    {
        var runs = request.TextRuns ?? [];
        if (
            runs.Count != 0
            && !string.Equals(
                string.Concat(runs.Select(run => run.Text)),
                request.Text,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidDataException(
                "Paragraph text runs must concatenate to the paragraph text."
            );
        }

        return runs;
    }

    private ParagraphTextRun[] MeasurePlaceholders(ParagraphRequest request, IReadOnlyList<ParagraphTextRun> runs)
    {
        var result = runs.ToArray();
        for (var i = 0; i < result.Length; i++)
        {
            if (result[i] is not { Placeholder: { } placeholder, Style: var style }) continue;
            var (ascent, descent) = GetTextRenderResources(style.fontFamily ?? request.FontFamily,
                (float)(style.fontSize ?? request.FontSize), SKColors.Black, style).Metrics("");
            result[i] = result[i] with { Placeholder = placeholder.Measure(ascent, descent) };
        }
        return result;
    }

    private (double Ascent, double Descent)[]? MeasureBackgrounds(ParagraphRequest request, IReadOnlyList<ParagraphTextRun> runs)
    {
        (double, double)[]? extents = null;
        for (var i = 0; i < runs.Count; i++)
        {
            if (runs[i].Style.background is null) continue;
            (extents ??= new (double, double)[runs.Count])[i] = runs[i].Placeholder is { } placeholder
                ? (placeholder.Ascent, placeholder.Descent)
                : MeasureTextRunExtent(request, runs[i]);
        }
        return extents;
    }

    private (double Ascent, double Descent) MeasureTextRunExtent(ParagraphRequest request, ParagraphTextRun run)
    {
        var style = run.Style;
        var metrics = GetTextRenderResources(
            style.fontFamily ?? request.FontFamily,
            (float)(style.fontSize ?? request.FontSize),
            SKColors.Black,
            style
        ).Metrics(run.Text);
        var naturalHeight = metrics.Ascent + metrics.Descent;
        var lineHeight = style.height switch
        {
            null => request.Height ?? naturalHeight,
            DorotiUiLibrary.kTextHeightNone => naturalHeight,
            { } multiplier => (style.fontSize ?? request.FontSize) * multiplier,
        };
        var extra = lineHeight - naturalHeight;
        var above =
            style.leadingDistribution == TextLeadingDistribution.even
                ? extra / 2
                : extra * metrics.Ascent / Math.Max(1, naturalHeight);
        return (metrics.Ascent + above, metrics.Descent + extra - above);
    }

    private double[] MeasureTextRuns(ParagraphRequest request, IReadOnlyList<ParagraphTextRun> runs)
    {
        if (runs.Count == 0)
        {
            return GetTextRenderResources(
                    request.FontFamily,
                    (float)request.FontSize,
                    ToColor(request.Color ?? new UiColor(0xFF000000))
                )
                .MeasureCodeUnitAdvances(request.Text);
        }

        var advances = new double[request.Text.Length];
        var offset = 0;
        foreach (var run in runs)
        {
            if (run.Placeholder is { } placeholder)
            {
                advances[offset] = placeholder.Width;
                offset += run.Text.Length;
                continue;
            }
            var style = run.Style;
            var resources = GetTextRenderResources(
                style.fontFamily ?? request.FontFamily,
                (float)(style.fontSize ?? request.FontSize),
                ToColor(
                    style.foreground?.color
                        ?? style.color
                        ?? request.Color
                        ?? new UiColor(0xFF000000)
                ),
                style
            );
            var runAdvances = resources.MeasureCodeUnitAdvances(run.Text);
            Array.Copy(runAdvances, 0, advances, offset, runAdvances.Length);
            offset += runAdvances.Length;
        }
        return advances;
    }

    private void DrawParagraphText(SKCanvas canvas, CanvasParagraphPayload draw)
    {
        var (paragraph, offset, backgrounds, foregrounds) = draw;
        using var costProfile = FrameworkWorkCounters.Enabled
            ? FrameworkWorkProfile.Begin(typeof(SkiaSceneRenderer), 24)
            : default;
#if DOROTI_SHAPED_PARAGRAPHS
        if (paragraph.HostPaintPayload is ShapedParagraphPaint shaped)
        {
            shaped.Draw(this, canvas, offset, backgrounds, foregrounds);
            return;
        }
#endif
        var lines = paragraph.PaintLines;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (backgrounds is not null)
                DrawLineParts(canvas, paragraph, line, offset, TextPaintParts.background, backgrounds);
            if ((paragraph.PaintParts & TextPaintParts.shadows) != 0)
                DrawLineParts(canvas, paragraph, line, offset, TextPaintParts.shadows, backgrounds);
            DrawLineGlyphs(canvas, paragraph, line, offset, foregrounds);
            if ((paragraph.PaintParts & TextPaintParts.decoration) != 0)
                DrawLineParts(canvas, paragraph, line, offset, TextPaintParts.decoration, backgrounds);
        }
    }

    private void DrawLineGlyphs(SKCanvas canvas, Paragraph paragraph, in ParagraphHostLineSnapshot line, Offset offset,
        IReadOnlyList<PaintSnapshot?>? foregrounds)
    {
        var x = (float)(offset.dx + line.Left);
        var baseline = (float)(offset.dy + line.Baseline);
        if (paragraph.TextRuns.Count == 0)
        {
            GetTextRenderResources(
                    paragraph.fontFamily,
                    (float)paragraph.fontSize,
                    ToColor(paragraph.color)
                )
                .DrawText(canvas, paragraph.text[line.Start..line.End], x, baseline);
            return;
        }
        var runStart = 0;
        for (var i = 0; i < paragraph.TextRuns.Count; i++)
        {
            var run = paragraph.TextRuns[i];
            var start = Math.Max(line.Start, runStart);
            var end = Math.Min(line.End, runStart + run.Text.Length);
            if (end > start && run.Placeholder is not null)
            {
                x += (float)paragraph.TextAdvance(start, end);
            }
            else if (end > start)
            {
                var style = run.Style;
                var resources = GetTextRenderResources(
                    style.fontFamily ?? paragraph.fontFamily,
                    (float)(style.fontSize ?? paragraph.fontSize),
                    ToColor(style.foreground?.color ?? style.color ?? paragraph.color),
                    style
                );
                using var foreground = foregrounds?[i] is { } value ? ToPaint(value) : null;
                resources.DrawText(
                    canvas,
                    run.Text[(start - runStart)..(end - runStart)],
                    x,
                    baseline,
                    foreground ?? resources.Paint
                );
                x += (float)paragraph.TextAdvance(start, end);
            }
            runStart += run.Text.Length;
            if (runStart >= line.End)
            {
                break;
            }
        }
    }

    private readonly record struct TextRenderKey(
        string FontFamily,
        float FontSize,
        SKColor Color,
        int Weight,
        bool Italic,
        float LetterSpacing,
        float WordSpacing,
        string FallbackFamilies,
        string Variations
    );

    private sealed class TextRenderResources : IDisposable
    {
        internal LinkedListNode<TextRenderKey>? Node;
        internal int FontResources => 1 + _fallbackByFamily.Count;

        // Accounting estimate of wrappers/maps and retained glyph positions;
        // excludes shared typeface data and Skia's native glyph caches. Never a
        // resident-memory metric.
        internal long EstimatedBytes =>
            256L + FontResources * 256L + _fallbackByCodePoint.Count * 32L
            + _primaryCoverage.Count * 16L
            + _spacedText.Count * 128L + _spacedTextCodeUnits * 12L;
        private const int MaxSpacedTextEntries = 32, MaxSpacedTextCodeUnits = 2048;
        private readonly Dictionary<(string Text, float X), SpacedText> _spacedText = [];
        private readonly LinkedList<(string Text, float X)> _spacedTextOrder = [];
        private int _spacedTextCodeUnits;
        private sealed record SpacedText(SKTextBlob Blob, LinkedListNode<(string Text, float X)> Node);
        private readonly TextFontResource _primary;
        private readonly SkiaFallbackFontCollection? _registeredFallbacks;
        private readonly SKFontStyle _fontStyle;
        private readonly string[] _preferredFamilies;
        private readonly IReadOnlyList<FontVariation>? _variations;
        private readonly SKTypeface _primarySource;
        private readonly float _letterSpacing,
            _wordSpacing;
#if DOROTI_SHAPED_PARAGRAPHS
        private readonly Dictionary<(int Codepoint, string? Locale), TextFontResource> _fallbackByCodePoint = [];
#else
        private readonly Dictionary<int, TextFontResource> _fallbackByCodePoint = [];
#endif
        // Whether the primary face draws a code point: 0 unknown, 1 yes, 2 no.
        private readonly byte[] _primaryAscii = new byte[128];
        private readonly Dictionary<int, bool> _primaryCoverage = [];
        private readonly Dictionary<string, TextFontResource> _fallbackByFamily = new(
            StringComparer.OrdinalIgnoreCase
        );

        internal TextRenderResources(
            string? fontFamily,
            float fontSize,
            SKColor color,
            SkiaFallbackFontCollection? registeredFallbacks,
            TextRenderKey key,
            IReadOnlyList<string>? fallbackFamilies,
            IReadOnlyList<FontVariation>? variations
        )
        {
            _registeredFallbacks = registeredFallbacks;
            _variations = SkiaFontVariations.Normalize(variations);
            _letterSpacing = key.LetterSpacing;
            _wordSpacing = key.WordSpacing;
            _fontStyle = new SKFontStyle(
                key.Weight,
                5,
                key.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright
            );
            // FromFamilyName silently returns the platform default for an unknown
            // name. Resolve the explicit fallback list before accepting that face.
            _preferredFamilies = new[] { fontFamily }
                .Concat(fallbackFamilies ?? [])
                .Where(family => !string.IsNullOrWhiteSpace(family))
                .Select(family => family!)
                .ToArray();
            SKTypeface? primary = null;
            var ownsPrimary = false;
            foreach (var family in _preferredFamilies)
            {
                primary = registeredFallbacks?.MatchFamily(family, _fontStyle);
                if (primary is not null)
                {
                    break;
                }

                primary = MatchPlatformFamily(family, _fontStyle);
                if (primary is not null)
                {
                    ownsPrimary = true;
                    break;
                }
            }
            if (primary is null)
            {
                primary = registeredFallbacks?.MatchFamily(registeredFallbacks.DefaultFamily, _fontStyle);
            }
            if (primary is null)
            {
                primary = MatchPlatformFamily("system-ui", _fontStyle)
                    ?? SKTypeface.FromFamilyName(null, _fontStyle);
                ownsPrimary = true;
            }
            _primarySource = primary;
            _primary = CreateFont(primary, fontSize, ownsPrimary);
            Paint = new SKPaint { Color = color, IsAntialias = true };
        }

        private static SKTypeface? MatchPlatformFamily(string family, SKFontStyle style)
        {
            if (OperatingSystem.IsBrowser())
                return null; // Wasm cannot discover CSS or OS typefaces.
            // Flutter's Cupertino names are aliases, not installed font names.
            if (family is "system-ui" or "CupertinoSystemText" or "CupertinoSystemDisplay")
            {
                string[] names = OperatingSystem.IsWindows() ? ["Segoe UI"]
                    : OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsIOS()
                        ? [".AppleSystemUIFont", "Helvetica Neue"]
                        : OperatingSystem.IsAndroid() ? ["Roboto", "sans-serif"]
                        : ["sans-serif"];
                foreach (var name in names)
                {
                    var face = SKFontManager.Default.MatchFamily(name, style);
                    if (face is not null)
                        return face;
                }
                return null;
            }
            return SKFontManager.Default.MatchFamily(family, style);
        }

        private TextFontResource CreateFont(SKTypeface typeface, float size, bool ownsTypeface)
        {
            var descriptor = _registeredFallbacks?.Descriptor(typeface);
            var clone = SkiaFontVariations.Clone(typeface, _fontStyle.Weight,
                (_registeredFallbacks?.Variations(typeface) ?? []).Concat(_variations ?? []).ToArray(), out var variableWeight);
            if (clone is not null)
            {
                if (ownsTypeface && !ReferenceEquals(typeface, clone))
                    TypefaceLease.Acquire(typeface, true).Dispose();
                typeface = clone;
                ownsTypeface = true;
            }
            var resource = new TextFontResource(typeface, size, ownsTypeface, descriptor);
            // Match Flutter/Skia's synthetic styles when a family lacks a face.
            resource.Font.Embolden = !variableWeight && _fontStyle.Weight >= 600 && (resource.Descriptor?.WeightMax ?? typeface.FontWeight) < 600;
            resource.Font.SkewX = _fontStyle.Slant != SKFontStyleSlant.Upright
                && (resource.Descriptor?.Slant ?? typeface.FontSlant) == SKFontStyleSlant.Upright ? -.25f : 0;
            return resource;
        }

        internal SKPaint Paint { get; }

        internal (double Ascent, double Descent) Metrics(string text)
        {
            var ascent = -(double)_primary.Font.Metrics.Ascent;
            var descent = (double)_primary.Font.Metrics.Descent;
            for (var index = 0; index < text.Length; )
            {
                var font = ResolveFont(CodePointAt(text, index, out var length)).Font;
                ascent = Math.Max(ascent, -font.Metrics.Ascent);
                descent = Math.Max(descent, font.Metrics.Descent);
                index += length;
            }
            return (ascent, descent);
        }

        internal void DrawText(SKCanvas canvas, string text, float x, float baseline) =>
            DrawText(canvas, text, x, baseline, Paint);

        // The paint decides only how the glyphs look. Their places never depend on it.
        internal void DrawText(SKCanvas canvas, string text, float x, float baseline, SKPaint paint)
        {
            if (text.Length == 0)
            {
                return;
            }

            if (_letterSpacing != 0 || _wordSpacing != 0)
            {
                // Retained Material labels are replayed while their containing
                // card scrolls. Preserve the original scalar/fallback-font
                // positioning, but resolve and measure it only once. The origin
                // is part of the key to retain float accumulation/rounding.
                if (text.Length <= MaxSpacedTextCodeUnits / 2 && float.IsFinite(x))
                {
                    var key = (text, x);
                    if (!_spacedText.TryGetValue(key, out var cached))
                    {
                        var blob = CreateSpacedText(text, x);
                        if (blob is not null)
                        {
                            while (_spacedText.Count >= MaxSpacedTextEntries
                                || _spacedTextCodeUnits + text.Length > MaxSpacedTextCodeUnits)
                            {
                                var oldest = _spacedTextOrder.First!;
                                _spacedText[oldest.Value].Blob.Dispose();
                                _spacedText.Remove(oldest.Value);
                                _spacedTextCodeUnits -= oldest.Value.Text.Length;
                                _spacedTextOrder.RemoveFirst();
                            }
                            cached = new SpacedText(blob, _spacedTextOrder.AddLast(key));
                            _spacedText.Add(key, cached);
                            _spacedTextCodeUnits += text.Length;
                        }
                    }
                    else
                    {
                        _spacedTextOrder.Remove(cached.Node);
                        _spacedTextOrder.AddLast(cached.Node);
                    }
                    if (cached is not null)
                    {
                        canvas.DrawText(cached.Blob, 0, baseline, paint);
                        return;
                    }
                }
                for (var index = 0; index < text.Length; )
                {
                    var font = ResolveFont(CodePointAt(text, index, out var length)).Font;
                    var glyph = text.Substring(index, length);
                    canvas.DrawText(
                        glyph,
                        x + (_letterSpacing / 2),
                        baseline,
                        SKTextAlign.Left,
                        font,
                        paint
                    );
                    x +=
                        font.MeasureText(glyph, Paint)
                        + _letterSpacing
                        + (glyph == " " ? _wordSpacing : 0);
                    index += length;
                }
                return;
            }

            var runStart = 0;
            var runFont = ResolveFont(CodePointAt(text, 0, out var firstLength));
            for (var index = firstLength; index < text.Length; )
            {
                var codePoint = CodePointAt(text, index, out var codePointLength);
                var font = ResolveFont(codePoint);
                if (!ReferenceEquals(font, runFont))
                {
                    var run = text[runStart..index];
                    canvas.DrawText(run, x, baseline, SKTextAlign.Left, runFont.Font, paint);
                    x += runFont.Font.MeasureText(run, Paint);
                    runStart = index;
                    runFont = font;
                }
                index += codePointLength;
            }

            canvas.DrawText(text[runStart..], x, baseline, SKTextAlign.Left, runFont.Font, paint);
        }

        private SKTextBlob? CreateSpacedText(string text, float x)
        {
            using var builder = new SKTextBlobBuilder();
            var glyphs = new ushort[text.Length];
            var positions = new SKPoint[text.Length];
            TextFontResource? runFont = null;
            var count = 0;
            void FlushRun()
            {
                if (count == 0) return;
                var run = builder.AllocatePositionedRun(runFont!.Font, count);
                run.SetGlyphs(glyphs.AsSpan(0, count));
                run.SetPositions(positions.AsSpan(0, count));
                count = 0;
            }
            for (var index = 0; index < text.Length; )
            {
                var codePoint = CodePointAt(text, index, out var length);
                // SKCanvas's string overload replaces malformed UTF-16 while
                // SKFont's glyph API accepts UTF-16 directly. Keep the original
                // path for those inputs rather than changing replacement glyphs.
                if (length == 1 && char.IsSurrogate(text[index])) return null;
                var font = ResolveFont(codePoint);
                if (!ReferenceEquals(font, runFont))
                {
                    FlushRun();
                    runFont = font;
                }
                var scalar = text.AsSpan(index, length);
                font.Font.GetGlyphs(scalar, glyphs.AsSpan(count, 1));
                positions[count++] = new SKPoint(x + _letterSpacing / 2, 0);
                x += font.Font.MeasureText(scalar, Paint) + _letterSpacing
                    + (text[index] == ' ' ? _wordSpacing : 0);
                index += length;
            }
            FlushRun();
            return builder.Build();
        }

        internal double[] MeasureCodeUnitAdvances(string text)
        {
            var advances = new double[text.Length];
            if (text.Length == 0)
            {
                return advances;
            }

            var runStart = 0;
            var runFont = ResolveFont(CodePointAt(text, 0, out var firstLength));
            for (var index = firstLength; index <= text.Length; )
            {
                TextFontResource? nextFont = null;
                var nextLength = 0;
                if (index < text.Length)
                {
                    nextFont = ResolveFont(CodePointAt(text, index, out nextLength));
                }

                if (index == text.Length || !ReferenceEquals(nextFont, runFont))
                {
                    var run = text.AsSpan(runStart, index - runStart);
                    var widths = runFont.Font.GetGlyphWidths(run, Paint);
                    var glyphIndex = 0;
                    for (var cursor = runStart; cursor < index; )
                    {
                        CodePointAt(text, cursor, out var codePointLength);
                        advances[cursor] =
                            glyphIndex < widths.Length
                                ? Math.Max(0, widths[glyphIndex++])
                                : Math.Max(
                                    0,
                                    runFont.Font.MeasureText(
                                        text.AsSpan(cursor, codePointLength),
                                        Paint
                                    )
                                );
                        advances[cursor] +=
                            _letterSpacing + (text[cursor] == ' ' ? _wordSpacing : 0);
                        cursor += codePointLength;
                    }
                    runStart = index;
                    if (nextFont is not null)
                    {
                        runFont = nextFont;
                    }
                }

                if (index == text.Length)
                {
                    break;
                }

                index += nextLength;
            }
            return advances;
        }

        private static int CodePointAt(string text, int index, out int length)
        {
            var first = text[index];
            if (
                char.IsHighSurrogate(first)
                && index + 1 < text.Length
                && char.IsLowSurrogate(text[index + 1])
            )
            {
                length = 2;
                return char.ConvertToUtf32(first, text[index + 1]);
            }
            length = 1;
            return first;
        }

        private TextFontResource ResolveFont(int codePoint) => ResolveFontWithLocale(codePoint, null);

        // The answer holds for as long as these resources live: registering a
        // font retires them. Asking costs two native glyph lookups, and a line
        // of text asks once for each character every time it is drawn.
        private bool PrimaryCovers(int codePoint)
        {
            if ((uint)codePoint < (uint)_primaryAscii.Length)
            {
                var known = _primaryAscii[codePoint];
                if (known == 0) _primaryAscii[codePoint] = known = ProbePrimary(codePoint) ? (byte)1 : (byte)2;
                return known == 1;
            }
            if (_primaryCoverage.TryGetValue(codePoint, out var covered)) return covered;
            if (_primaryCoverage.Count >= 4096) _primaryCoverage.Clear();
            _primaryCoverage.Add(codePoint, covered = ProbePrimary(codePoint));
            return covered;
        }

        private bool ProbePrimary(int codePoint) =>
            _primary.Font.ContainsGlyph(codePoint) && (_registeredFallbacks?.Covers(_primarySource, codePoint) ?? true);

        private TextFontResource ResolveFontWithLocale(int codePoint, string? language)
        {
            if (PrimaryCovers(codePoint))
            {
                return _primary;
            }

#if DOROTI_SHAPED_PARAGRAPHS
            var key = (codePoint, language);
#else
            var key = codePoint;
#endif
            if (_fallbackByCodePoint.TryGetValue(key, out var cached))
            {
                return cached;
            }

            // Bound the lookup memo without disposing fonts referenced by the
            // current text run. Owned fonts live until the outer entry retires.
            if (_fallbackByCodePoint.Count >= 512)
                _fallbackByCodePoint.Clear();
            // An explicit fallback is per glyph, not just a substitute for a
            // missing primary family. Keep it ahead of host/global fallbacks.
            foreach (var family in _preferredFamilies)
            {
                var face = _registeredFallbacks?.MatchFamily(family, _fontStyle, codePoint);
                var ownsFace = face is null;
                face ??= MatchPlatformFamily(family, _fontStyle);
                if (face is null) continue;
                var faceKey = $"preferred:{family}:{face.Handle}";
                if (!_fallbackByFamily.TryGetValue(faceKey, out var preferred))
                {
                    preferred = CreateFont(face, _primary.Font.Size, ownsFace);
                    _fallbackByFamily.Add(faceKey, preferred);
                }
                else if (ownsFace) TypefaceLease.Acquire(face, true).Dispose();
                if (preferred.Font.ContainsGlyph(codePoint))
                {
                    _fallbackByCodePoint.Add(key, preferred);
                    return preferred;
                }
            }
            var registeredTypeface = _registeredFallbacks?.MatchCharacter(codePoint, _fontStyle);
            if (registeredTypeface is not null)
            {
                if (
                    !_fallbackByFamily.TryGetValue(
                        $"face:{registeredTypeface.Handle}",
                        out var registered
                    )
                )
                {
                    registered = CreateFont(
                        registeredTypeface,
                        _primary.Font.Size,
                        ownsTypeface: false
                    );
                    _fallbackByFamily.Add($"face:{registeredTypeface.Handle}", registered);
                }
                _fallbackByCodePoint.Add(key, registered);
                return registered;
            }

            var matchedTypeface = OperatingSystem.IsBrowser() ? null : SKFontManager.Default.MatchCharacter(
                _primary.FamilyName,
                _fontStyle,
                language is null ? null : [language],
                codePoint
            );
            if (matchedTypeface is null)
            {
                _registeredFallbacks?.ReportMissingCharacter(codePoint);
                _fallbackByCodePoint.Add(key, _primary);
                return _primary;
            }

            if (!_fallbackByFamily.TryGetValue($"face:{matchedTypeface.Handle}", out var fallback))
            {
                fallback = CreateFont(matchedTypeface, _primary.Font.Size, ownsTypeface: true);
                _fallbackByFamily.Add($"face:{matchedTypeface.Handle}", fallback);
            }
            else
            {
                TypefaceLease.Acquire(matchedTypeface, true).Dispose();
            }
            _fallbackByCodePoint.Add(key, fallback);
            return fallback;
        }

        public void Dispose()
        {
            foreach (var cached in _spacedText.Values) cached.Blob.Dispose();
            _spacedText.Clear();
            _spacedTextOrder.Clear();
            _spacedTextCodeUnits = 0;
            Paint.Dispose();
            _fontStyle.Dispose();
            foreach (var fallback in _fallbackByFamily.Values)
            {
                fallback.Dispose();
            }

            _primary.Dispose();
        }

        internal TextFontResource PrimaryFont => _primary;

#if DOROTI_SHAPED_PARAGRAPHS
        internal TextFontResource ResolveClusterFont(ReadOnlySpan<char> cluster, string language)
        {
            if (cluster.Length == 1 && cluster[0] is >= ' ' and <= '~')
                return _primary.CoversGlyph(cluster[0]) ? _primary : ResolveFontWithLocale(cluster[0], language);

            if (CoversCluster(_primary, cluster))
                return _primary;

            // Try the installed and registered faces for each visible member.
            // Choose one face for the whole grapheme, including its marks.
            TextFontResource? first = null;
            foreach (var rune in cluster.EnumerateRunes())
            {
                if (!RequiresGlyph(rune)) continue;
                var candidate = ResolveFontWithLocale(rune.Value, language);
                first ??= candidate;
                if (CoversCluster(candidate, cluster))
                    return candidate;
            }
            return first ?? _primary;
        }

        private static bool CoversCluster(TextFontResource resource, ReadOnlySpan<char> text)
        {
            foreach (var rune in text.EnumerateRunes())
                if (!resource.CoversGlyph(rune.Value) && RequiresGlyph(rune))
                    return false;
            return true;
        }

        private static bool RequiresGlyph(System.Text.Rune rune) =>
            System.Text.Rune.GetUnicodeCategory(rune) is not (System.Globalization.UnicodeCategory.Control
                or System.Globalization.UnicodeCategory.Format)
            && rune.Value is not (>= 0xFE00 and <= 0xFE0F or >= 0xE0100 and <= 0xE01EF);
#endif

        internal sealed class TextFontResource(
            SKTypeface typeface,
            float fontSize,
            bool ownsTypeface,
            SkiaFontFaceDescriptor? descriptor
        ) : IDisposable
        {
            private readonly TypefaceLease _typefaceLease = TypefaceLease.Acquire(typeface, ownsTypeface);
            internal SKTypeface Typeface { get; } = typeface;
            internal SKFont Font { get; } = new(typeface, fontSize);
            internal SkiaFontFaceDescriptor? Descriptor { get; } = descriptor;
#if DOROTI_SHAPED_PARAGRAPHS
            private HarfBuzzSharp.Font? _shapingFont;
            private SKFont? _recordingFont;
            private UInt128? _asciiGlyphs;
            internal HarfBuzzSharp.Font ShapingFont => _shapingFont ??= CreateShapingFont(Typeface);

            // A recorded paragraph may build its blob after this font resource
            // was evicted. The immutable copy owns a native typeface reference.
            internal SKFont RecordingFont => _recordingFont ??= new(Typeface, Font.Size, Font.ScaleX, Font.SkewX)
            {
                Embolden = Font.Embolden,
                Edging = Font.Edging,
                Hinting = Font.Hinting,
                Subpixel = Font.Subpixel,
            };

            internal bool CoversGlyph(int codePoint)
            {
                if (Descriptor is not null && !Descriptor.Covers(codePoint)) return false;
                if (codePoint is < ' ' or > '~') return Font.ContainsGlyph(codePoint);
                var coverage = _asciiGlyphs ??= ReadAsciiGlyphs();
                return (coverage & (UInt128.One << (codePoint - ' '))) != 0;
            }

            private UInt128 ReadAsciiGlyphs()
            {
                const int length = '~' - ' ' + 1;
                Span<char> text = stackalloc char[length];
                Span<ushort> glyphs = stackalloc ushort[length];
                for (var i = 0; i < text.Length; i++) text[i] = (char)(' ' + i);
                Font.GetGlyphs(text, glyphs);

                UInt128 coverage = 0;
                for (var i = 0; i < glyphs.Length; i++)
                    if (glyphs[i] != 0) coverage |= UInt128.One << i;
                return coverage;
            }
#endif
            internal string FamilyName
            {
                get
                {
                    ObjectDisposedException.ThrowIf(Typeface.Handle == IntPtr.Zero, Typeface);
                    return Typeface.FamilyName;
                }
            }

            public void Dispose()
            {
#if DOROTI_SHAPED_PARAGRAPHS
                _shapingFont?.Dispose();
                _recordingFont = null;
#endif
                Font.Dispose();
                _typefaceLease.Dispose();
            }
        }

        // Skia may return the same managed wrapper for a cached native typeface.
        // Its lifetime therefore spans every text resource and rendering view.
        private sealed class TypefaceLease : IDisposable
        {
            private sealed class Owners { internal int Count; internal bool Owned; }
            private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SKTypeface, Owners> OwnersByFace = new();
            private static readonly object Gate = new();
            private readonly SKTypeface _face;
            private readonly Owners _owners;
            private bool _disposed;
            private TypefaceLease(SKTypeface face, Owners owners) { _face = face; _owners = owners; }
            internal static TypefaceLease Acquire(SKTypeface face, bool owned)
            {
                lock (Gate)
                {
                    ObjectDisposedException.ThrowIf(face.Handle == IntPtr.Zero, face);
                    var owners = OwnersByFace.GetValue(face, _ => new());
                    owners.Count++;
                    owners.Owned |= owned;
                    return new(face, owners);
                }
            }
            public void Dispose()
            {
                lock (Gate)
                {
                    if (_disposed) return;
                    _disposed = true;
                    if (--_owners.Count != 0) return;
                    OwnersByFace.Remove(_face);
                    if (_owners.Owned) _face.Dispose();
                }
            }
        }
    }

    private SKPaint ToPaint(PaintSnapshot value)
    {
        using var costProfile = FrameworkWorkCounters.Enabled
            ? FrameworkWorkProfile.Begin(typeof(SkiaSceneRenderer), 22)
            : default;
        var paint = new SKPaint
        {
            Color = ToColor(value.Color),
            Style = value.Style == PaintingStyle.stroke ? SKPaintStyle.Stroke : SKPaintStyle.Fill,
            StrokeWidth = (float)value.StrokeWidth,
            IsAntialias = value.IsAntiAlias,
            BlendMode = ToBlend(value.BlendMode),
            StrokeCap = value.StrokeCap switch
            {
                StrokeCap.round => SKStrokeCap.Round,
                StrokeCap.square => SKStrokeCap.Square,
                _ => SKStrokeCap.Butt,
            },
            StrokeJoin = value.StrokeJoin switch
            {
                StrokeJoin.round => SKStrokeJoin.Round,
                StrokeJoin.bevel => SKStrokeJoin.Bevel,
                _ => SKStrokeJoin.Miter,
            },
        };
        if (value.Shader is not null)
        {
            // SKPaint retains its native shader reference. Release the temporary
            // wrapper on the render owner instead of leaving it to finalization.
            using var shader = ToShader(value.Shader);
            paint.Shader = shader;
            // Flutter dithers gradients by default. Skia leaves other shaders on
            // 8-bit targets untouched, so solid fills and images keep their pixels.
            paint.IsDither = value.Shader is GradientShaderSnapshot;
        }

        if (value.ColorFilter is not null)
        {
            using var filter = ToColorFilter(value.ColorFilter);
            paint.ColorFilter = filter;
        }

        if (value.MaskFilter is { sigma: > 0 } blur)
        {
            using var filter = SKMaskFilter.CreateBlur(
                blur.style switch
                {
                    BlurStyle.solid => SKBlurStyle.Solid,
                    BlurStyle.outer => SKBlurStyle.Outer,
                    BlurStyle.inner => SKBlurStyle.Inner,
                    _ => SKBlurStyle.Normal,
                },
                (float)blur.sigma
            );
            paint.MaskFilter = filter;
        }
        return paint;
    }

    private SKPaint FilterPaint(ImageFilterSnapshot filter) =>
        new() { ImageFilter = GetImageFilter(filter) };

    private SKImageFilter GetImageFilter(ImageFilterSnapshot filter)
    {
        if (_imageFilterResources.TryGetValue(filter, out var resource))
        {
            return resource;
        }

        if (_imageFilterResources.Count >= MaxImageFilterResources)
        {
            var oldest = _imageFilterResources.First();
            _imageFilterResources.Remove(oldest.Key);
            oldest.Value.Dispose();
        }
        resource = CreateImageFilter(filter);
        _imageFilterResources.Add(filter, resource);
        return resource;
    }

    private SKImageFilter CreateImageFilter(ImageFilterSnapshot filter)
    {
        if (filter.Morphology is { } morphology)
        {
            return morphology == ImageFilterMorphology.dilate
                ? SKImageFilter.CreateDilate((float)filter.RadiusX, (float)filter.RadiusY)
                : SKImageFilter.CreateErode((float)filter.RadiusX, (float)filter.RadiusY);
        }
        if (filter.Shader is not null || filter.VariableBlur is not null)
        {
            throw new InvalidOperationException(
                "Shader image filters must be rendered through Doroti's GPU offscreen input path."
            );
        }

        if (filter.Outer is not null && filter.Inner is not null)
        {
            using var outer = CreateImageFilter(filter.Outer);
            using var inner = CreateImageFilter(filter.Inner);
            return SKImageFilter.CreateCompose(outer, inner);
        }
        if (filter.ColorFilter is not null)
        {
            using var color = ToColorFilter(filter.ColorFilter);
            if (filter.Inner is null)
            {
                return SKImageFilter.CreateColorFilter(color);
            }

            using var inner = CreateImageFilter(filter.Inner);
            return SKImageFilter.CreateColorFilter(color, inner);
        }
        if (filter.Matrix4 is not null)
        {
            return SKImageFilter.CreateMatrix(
                ToMatrix(filter.Matrix4),
                ToSamplingOptions(filter.FilterQuality),
                null
            );
        }

        var blur = SKImageFilter.CreateBlur(
            (float)filter.SigmaX,
            (float)filter.SigmaY,
            filter.TileMode switch
            {
                TileMode.repeated => SKShaderTileMode.Repeat,
                TileMode.mirror => SKShaderTileMode.Mirror,
                TileMode.decal => SKShaderTileMode.Decal,
                _ => SKShaderTileMode.Clamp,
            }
        );
        if (filter.PlatformEffectIntent is not { Saturation: not 1 } intent)
        {
            return blur;
        }
        // Raster-only PlatformEffect uses the same intent. Native adapters negotiate
        // saturation separately in the planner; no backend silently drops it.
        var saturation = (float)intent.Saturation;
        var red = .2126f * (1 - saturation);
        var green = .7152f * (1 - saturation);
        var blue = .0722f * (1 - saturation);
        using (blur)
        using (
            var color = SKColorFilter.CreateColorMatrix([
                red + saturation,
                green,
                blue,
                0,
                0,
                red,
                green + saturation,
                blue,
                0,
                0,
                red,
                green,
                blue + saturation,
                0,
                0,
                0,
                0,
                0,
                1,
                0,
            ])
        )
        {
            return SKImageFilter.CreateColorFilter(color, blur);
        }
    }

    private SKShader ToShader(ShaderSnapshot value) =>
        value switch
        {
            GradientShaderSnapshot gradient => ToGradientShader(gradient),
            ImageShaderSnapshot image => ToImageShader(image),
            FragmentShaderSnapshot fragment => DorotiSkiaRuntimeEffects.CreateShader(
                fragment,
                CreateImageShader,
                RuntimeEffectBackend,
                _contextGeneration,
                _runtimeEffectContextOwner
            ),
            UnsupportedShaderSnapshot unsupported => throw new NotSupportedException(
                $"The Doroti Skia backend rejects shader family '{unsupported.Family}'."
            ),
            _ => throw new NotSupportedException(
                $"The Doroti Skia backend rejects shader snapshot '{value.GetType().Name}'."
            ),
        };

    private static SKShader ToGradientShader(GradientShaderSnapshot value)
    {
        // Plain loops: on WebAssembly LINQ is built for size and copies an
        // indexed list one element at a time through its enumerator.
        var colors = new SKColor[value.Colors.Count];
        for (var i = 0; i < colors.Length; i++) colors[i] = ToColor(value.Colors[i]);
        var stops = new float[value.Stops.Count];
        for (var i = 0; i < stops.Length; i++) stops[i] = (float)value.Stops[i];
        var tile = ToTileMode(value.TileMode);
        var matrix = value.Matrix4 is null ? SKMatrix.Identity : ToMatrix(value.Matrix4);
        if (value.Begin is { } begin && value.End is { } end)
        {
            return SKShader.CreateLinearGradient(
                new((float)begin.dx, (float)begin.dy),
                new((float)end.dx, (float)end.dy),
                colors,
                stops,
                tile,
                matrix
            );
        }

        if (value.Center is { } center && value.Radius > 0)
        {
            return SKShader.CreateRadialGradient(
                new((float)center.dx, (float)center.dy),
                (float)value.Radius,
                colors,
                stops,
                tile,
                matrix
            );
        }

        if (value.Center is { } sweepCenter)
        {
            return SKShader.CreateSweepGradient(
                new((float)sweepCenter.dx, (float)sweepCenter.dy),
                colors,
                stops,
                tile,
                (float)(value.StartAngle * 180 / Math.PI),
                (float)(value.EndAngle * 180 / Math.PI),
                matrix
            );
        }

        throw new InvalidDataException("Doroti gradient shader has no supported geometry.");
    }

    private static SKShader ToImageShader(ImageShaderSnapshot value)
    {
        if (value.Image.HostHandle is not SkiaImageHandle handle)
        {
            throw new InvalidDataException("Doroti image shader has no native image handle.");
        }

        return handle.Image.ToShader(
            ToTileMode(value.TileModeX),
            ToTileMode(value.TileModeY),
            ToSamplingOptions(value.FilterQuality ?? FilterQuality.none),
            ToMatrix(value.Matrix4)
        );
    }

    private static SKShader CreateImageShader(UiImage image)
    {
        if (image.HostHandle is not SkiaImageHandle handle)
        {
            throw new InvalidDataException(
                "Doroti fragment shader sampler has no native image handle."
            );
        }

        return handle.Image.ToShader(
            SKShaderTileMode.Clamp,
            SKShaderTileMode.Clamp,
            SKSamplingOptions.Default
        );
    }

    private static SKColorFilter ToColorFilter(ColorFilterSnapshot value) =>
        value.Kind switch
        {
            ColorFilterKind.mode => SKColorFilter.CreateBlendMode(
                value.Color is null
                    ? throw new InvalidDataException("Mode color filter has no color.")
                    : ToColor(value.Color),
                ToBlend(value.BlendMode)
            ),
            ColorFilterKind.matrix => SKColorFilter.CreateColorMatrix(
                value.Matrix?.Select(item => (float)item).ToArray()
                    ?? throw new InvalidDataException("Matrix color filter has no matrix.")
            ),
            ColorFilterKind.linearToSrgbGamma => SKColorFilter.CreateLinearToSrgbGamma(),
            ColorFilterKind.srgbToLinearGamma => SKColorFilter.CreateSrgbToLinearGamma(),
            _ => throw new NotSupportedException(
                $"Unsupported Doroti color filter '{value.Kind}'."
            ),
        };

    private static SKShaderTileMode ToTileMode(TileMode value) =>
        value switch
        {
            TileMode.repeated => SKShaderTileMode.Repeat,
            TileMode.mirror => SKShaderTileMode.Mirror,
            TileMode.decal => SKShaderTileMode.Decal,
            _ => SKShaderTileMode.Clamp,
        };

    private static SKPointMode ToPointMode(PointMode value) =>
        value switch
        {
            PointMode.lines => SKPointMode.Lines,
            PointMode.polygon => SKPointMode.Polygon,
            _ => SKPointMode.Points,
        };

    private static SKPoint ToPoint(Offset value) => new((float)value.dx, (float)value.dy);

    private static SKSamplingOptions ToSamplingOptions(FilterQuality value) =>
        value switch
        {
            FilterQuality.low => new SKSamplingOptions(SKFilterMode.Linear),
            FilterQuality.medium => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
            FilterQuality.high => new SKSamplingOptions(SKCubicResampler.Mitchell),
            _ => new SKSamplingOptions(SKFilterMode.Nearest),
        };

    private void DrawShadow(SKCanvas canvas, CanvasShadowPayload shadow)
    {
        var elevation = Math.Max(0, shadow.Elevation) * _shadowDeviceScale;
        if (elevation <= 0 || shadow.Color.alpha == 0)
        {
            return;
        }

        using var path = ToPath(shadow.Path);
        path.Transform(canvas.TotalMatrix);
        var ambientRadius = Math.Min(elevation * 0.5, 150);
        var ambientBlur = 0.5 * ambientRadius * (1 + (elevation / 128));
        var ambientStroke = 0.5 * (ambientRadius - ambientBlur);
        var ambient = new SKColor(
            0,
            0,
            0,
            (byte)Math.Round(shadow.Color.alpha * 0.039, MidpointRounding.AwayFromZero)
        );
        var spot = TonalSpotColor(ToColor(shadow.Color));
        var saved = canvas.Save();
        try
        {
            canvas.ResetMatrix();
            if (!shadow.TransparentOccluder)
            {
                canvas.ClipPath(path, SKClipOperation.Difference, true);
            }

            DrawPass(0, ambient, ambientBlur, ambientStroke);
            DrawPass(elevation, spot, elevation * (800.0 / 600), 0);
        }
        finally
        {
            canvas.RestoreToCount(saved);
        }

        void DrawPass(double offsetY, SKColor color, double radius, double stroke)
        {
            if (color.Alpha == 0)
            {
                return;
            }

            using var mask = SKMaskFilter.CreateBlur(
                SKBlurStyle.Normal,
                (float)((radius * 0.57735) + 0.5),
                false
            );
            using var paint = new SKPaint
            {
                Color = color,
                MaskFilter = mask,
                IsAntialias = true,
                Style = stroke > 0 ? SKPaintStyle.StrokeAndFill : SKPaintStyle.Fill,
                StrokeWidth = (float)Math.Max(0, stroke),
            };
            var save = canvas.Save();
            canvas.Translate(0, (float)offsetY);
            canvas.DrawPath(path, paint);
            canvas.RestoreToCount(save);
        }
    }

    // Skia's tonal color and blur fallback equations, used because SkiaSharp
    // does not expose SkShadowUtils. CanvasKit uses Skia's tessellated path.
    // https://github.com/google/skia/blob/main/src/utils/SkShadowUtils.cpp
    private static SKColor TonalSpotColor(SKColor color)
    {
        var alpha = Math.Round(color.Alpha * 0.25, MidpointRounding.AwayFromZero) / 255;
        if (alpha == 0)
        {
            return SKColors.Transparent;
        }

        var luminance =
            (
                Math.Max(color.Red, Math.Max(color.Green, color.Blue))
                + Math.Min(color.Red, Math.Min(color.Green, color.Blue))
            ) / 510.0;
        var adjusted = (2.6 + ((-2.66667 + (1.06667 * alpha)) * alpha)) * alpha;
        var colorAlpha = Math.Clamp(
            adjusted * (3.544762 + ((-4.891428 + (2.3466 * luminance)) * luminance)) * luminance,
            0,
            1
        );
        var greyAlpha = Math.Clamp(alpha * (1 - (0.4 * luminance)), 0, 1);
        var colorScale = colorAlpha * (1 - greyAlpha);
        var tonalAlpha = colorScale + greyAlpha;
        var scale = colorScale / tonalAlpha;
        return new SKColor(
            (byte)(scale * color.Red),
            (byte)(scale * color.Green),
            (byte)(scale * color.Blue),
            (byte)(tonalAlpha * 255.999)
        );
    }

    internal static SKPath ToPath(UiPath path)
    {
        using var costProfile = FrameworkWorkCounters.Enabled
            ? FrameworkWorkProfile.Begin(typeof(SkiaSceneRenderer), 23)
            : default;
        using var builder = new SKPathBuilder
        {
            FillType =
                path.fillType == PathFillType.evenOdd
                    ? SKPathFillType.EvenOdd
                    : SKPathFillType.Winding,
        };
        var verbs = path.Verbs;
        var values = path.Values;
        var at = 0;
        foreach (var verb in verbs)
        {
            var a = values.Slice(at, PathVerbs.ArgumentCount(verb));
            at += a.Length;
            switch (verb)
            {
                case PathVerb.MoveTo:
                    builder.MoveTo((float)a[0], (float)a[1]);
                    break;
                case PathVerb.LineTo:
                    builder.LineTo((float)a[0], (float)a[1]);
                    break;
                case PathVerb.RelativeMoveTo:
                    builder.RMoveTo((float)a[0], (float)a[1]);
                    break;
                case PathVerb.RelativeLineTo:
                    builder.RLineTo((float)a[0], (float)a[1]);
                    break;
                case PathVerb.QuadraticBezierTo:
                    builder.QuadTo((float)a[0], (float)a[1], (float)a[2], (float)a[3]);
                    break;
                case PathVerb.ConicTo:
                    builder.ConicTo(
                        (float)a[0],
                        (float)a[1],
                        (float)a[2],
                        (float)a[3],
                        (float)a[4]
                    );
                    break;
                case PathVerb.CubicTo:
                    builder.CubicTo(
                        (float)a[0],
                        (float)a[1],
                        (float)a[2],
                        (float)a[3],
                        (float)a[4],
                        (float)a[5]
                    );
                    break;
                case PathVerb.AddRect:
                    builder.AddRect(
                        new((float)a[0], (float)a[1], (float)a[2], (float)a[3]),
                        SKPathDirection.Clockwise
                    );
                    break;
                case PathVerb.AddOval:
                    builder.AddOval(
                        new((float)a[0], (float)a[1], (float)a[2], (float)a[3]),
                        SKPathDirection.Clockwise
                    );
                    break;
                case PathVerb.AddArc:
                    builder.AddArc(
                        new((float)a[0], (float)a[1], (float)a[2], (float)a[3]),
                        (float)(a[4] * 180 / Math.PI),
                        (float)(a[5] * 180 / Math.PI)
                    );
                    break;
                case PathVerb.ArcTo:
                    builder.ArcTo(
                        new((float)a[0], (float)a[1], (float)a[2], (float)a[3]),
                        (float)(a[4] * 180 / Math.PI),
                        (float)(a[5] * 180 / Math.PI),
                        a[6] != 0
                    );
                    break;
                case PathVerb.ArcToPoint:
                    // Flutter passes the rotation to SkPath::arcTo in degrees, as given.
                    builder.ArcTo(
                        (float)a[2],
                        (float)a[3],
                        (float)a[4],
                        a[5] != 0 ? SKPathArcSize.Large : SKPathArcSize.Small,
                        a[6] != 0 ? SKPathDirection.Clockwise : SKPathDirection.CounterClockwise,
                        (float)a[0],
                        (float)a[1]
                    );
                    break;
                case PathVerb.AddRSuperellipse:
                    using (
                        var superellipse = SkiaRSuperellipsePath.Create(
                            new RSuperellipse(
                                Rect.fromLTRB(a[0], a[1], a[2], a[3]),
                                Radius.elliptical(a[4], a[5]),
                                Radius.elliptical(a[6], a[7]),
                                Radius.elliptical(a[8], a[9]),
                                Radius.elliptical(a[10], a[11])
                            )
                        )
                    )
                    {
                        builder.AddPath(superellipse);
                    }

                    break;
                case PathVerb.AddRRect:
                    using (var rounded = new SKRoundRect())
                    {
                        rounded.SetRectRadii(
                            new((float)a[0], (float)a[1], (float)a[2], (float)a[3]),
                            [
                                new SKPoint((float)a[4], (float)a[5]),
                                new SKPoint((float)a[6], (float)a[7]),
                                new SKPoint((float)a[8], (float)a[9]),
                                new SKPoint((float)a[10], (float)a[11]),
                            ]
                        );
                        builder.AddRoundRect(rounded, SKPathDirection.Clockwise);
                    }
                    break;
                case PathVerb.Close:
                    builder.Close();
                    break;
            }
        }
        return builder.Detach();
    }

    private static SKPath ToPath(RRect value)
    {
        using var builder = new SKPathBuilder();
        using var roundRect = new SKRoundRect();
        roundRect.SetRectRadii(
            ToRect(value.outerRect),
            [
                new((float)value.tlRadius.x, (float)value.tlRadius.y),
                new((float)value.trRadius.x, (float)value.trRadius.y),
                new((float)value.brRadius.x, (float)value.brRadius.y),
                new((float)value.blRadius.x, (float)value.blRadius.y),
            ]
        );
        builder.AddRoundRect(roundRect, SKPathDirection.Clockwise);
        return builder.Detach();
    }

    private void DrawRRect(SKCanvas canvas, CanvasRRectPayload draw)
    {
        using var paint = ToPaint(draw.Paint);
        var rrect = draw.RRect;
        if (
            rrect.tlRadius == Radius.zero
            && rrect.trRadius == Radius.zero
            && rrect.brRadius == Radius.zero
            && rrect.blRadius == Radius.zero
        )
        {
            canvas.DrawRect(ToRect(rrect.outerRect), paint);
            return;
        }
        if (IsOval(rrect))
        {
            canvas.DrawOval(ToRect(rrect.outerRect), paint);
            return;
        }
        using var path = ToPath(rrect);
        canvas.DrawPath(path, paint);
    }

    // Corners that cover the whole rectangle make an oval, but the numbers seldom say so
    // exactly: a thumb of radius shortestSide / 2, on a rectangle that is square except for
    // rounding, has one side a hair longer than two radii. Skia blurs the shadow of an oval
    // in the pass that draws it and the shadow of any other shape through offscreen passes
    // of its own, so the hair must not decide which one it gets.
    private static bool IsOval(RRect value)
    {
        const double slack = 1 - 1e-6;
        var scaled = value.scaleRadii();
        var x = scaled.width / 2 * slack;
        var y = scaled.height / 2 * slack;
        return x > 0
            && y > 0
            && Covers(scaled.tlRadius)
            && Covers(scaled.trRadius)
            && Covers(scaled.brRadius)
            && Covers(scaled.blRadius);

        bool Covers(Radius radius) => radius.x >= x && radius.y >= y;
    }

    private void DrawDRRect(SKCanvas canvas, CanvasDRRectPayload draw)
    {
        using var paint = ToPaint(draw.Paint);
        using var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        builder.AddRoundRect(
            ToRect(draw.Outer.outerRect),
            (float)draw.Outer.tlRadiusX,
            (float)draw.Outer.tlRadiusY,
            SKPathDirection.Clockwise
        );
        builder.AddRoundRect(
            ToRect(draw.Inner.outerRect),
            (float)draw.Inner.tlRadiusX,
            (float)draw.Inner.tlRadiusY,
            SKPathDirection.Clockwise
        );
        using var path = builder.Detach();
        canvas.DrawPath(path, paint);
    }

    private static SKRect ToRect(Rect value) =>
        new((float)value.left, (float)value.top, (float)value.right, (float)value.bottom);

    private static bool IsFinite(SKRect value) =>
        float.IsFinite(value.Left)
        && float.IsFinite(value.Top)
        && float.IsFinite(value.Right)
        && float.IsFinite(value.Bottom);

    private static SKColor ToColor(UiColor value) =>
        new((byte)value.red, (byte)value.green, (byte)value.blue, (byte)value.alpha);

    // Indexed by BlendMode. The two enums are matched by name, once, so the table
    // does not depend on the numbers SkiaSharp gives its values.
    private static readonly SKBlendMode[] SkiaBlendModes = Array.ConvertAll(
        Enum.GetNames<BlendMode>(),
        name =>
            Enum.TryParse<SKBlendMode>(name, true, out var result) ? result : SKBlendMode.SrcOver
    );

    // Every paint goes through here.
    internal static SKBlendMode ToBlend(BlendMode value) =>
        (uint)value < (uint)SkiaBlendModes.Length
            ? SkiaBlendModes[(int)value]
            : SKBlendMode.SrcOver;

    private static void Concat(SKCanvas canvas, IReadOnlyList<double> matrix)
    {
        canvas.Concat(ToMatrix(matrix));
    }

    internal static SKMatrix ToMatrix(IReadOnlyList<double> matrix)
    {
        if (matrix.Count < 16)
        {
            throw new InvalidDataException("A Doroti transform must contain 16 values.");
        }

        return new SKMatrix
        {
            ScaleX = (float)matrix[0],
            SkewX = (float)matrix[4],
            TransX = (float)matrix[12],
            SkewY = (float)matrix[1],
            ScaleY = (float)matrix[5],
            TransY = (float)matrix[13],
            Persp0 = (float)matrix[3],
            Persp1 = (float)matrix[7],
            Persp2 = (float)matrix[15],
        };
    }

    private sealed class SkiaImageHandle : IDorotiImageHandle
    {
        private readonly SharedImage _shared;

        internal SkiaImageHandle(SKImage image) => _shared = new(image);

        private SkiaImageHandle(SharedImage shared)
        {
            _shared = shared;
            Interlocked.Increment(ref shared.References);
        }

        internal SKImage Image => _shared.Image;
        public object StorageIdentity => _shared;

        public IDorotiImageHandle Clone() => new SkiaImageHandle(_shared);

        public ValueTask<Runtime.ByteData> ReadBytesAsync(ImageByteFormat format)
        {
            if (format == ImageByteFormat.png)
            {
                using var encoded =
                    Image.Encode(SKEncodedImageFormat.Png, 100)
                    ?? throw new InvalidOperationException("Skia PNG encoding failed.");
                return ValueTask.FromResult(
                    new Runtime.ByteData(new Runtime.Uint8List(encoded.ToArray()))
                );
            }
            var alpha =
                format == ImageByteFormat.rawStraightRgba
                    ? SKAlphaType.Unpremul
                    : SKAlphaType.Premul;
            // rawUnmodified is canonicalized to this host's tightly packed RGBA8/premultiplied storage.
            using var colorSpace = SKColorSpace.CreateSrgb();
            using var bitmap = new SKBitmap(
                new SKImageInfo(Image.Width, Image.Height, SKColorType.Rgba8888, alpha, colorSpace)
            );
            if (!Image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
            {
                throw new InvalidOperationException("Skia image pixel readback failed.");
            }

            var bytes = new byte[checked(Image.Width * Image.Height * 4)];
            for (var row = 0; row < Image.Height; row++)
            {
                System.Runtime.InteropServices.Marshal.Copy(
                    bitmap.GetPixels() + (row * bitmap.RowBytes),
                    bytes,
                    row * Image.Width * 4,
                    Image.Width * 4
                );
            }

            return ValueTask.FromResult(new Runtime.ByteData(new Runtime.Uint8List(bytes)));
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _shared.References) == 0)
            {
                _shared.Image.Dispose();
            }
        }

        private sealed class SharedImage(SKImage image)
        {
            internal readonly SKImage Image = image;
            internal int References = 1;
        }
    }
}
