using Doroti.Runtime;

namespace Doroti.Ui;

/// <summary>Managed Doroti UI dispatcher. Every callback carries its originating view.</summary>
public sealed class PlatformDispatcher : IDisposable
{
    private static readonly AsyncLocal<PlatformDispatcher?> ActiveDispatcher = new();
    private readonly object _gate = new();
    private readonly object _dispatchGate = new();
    private readonly Dictionary<ulong, DorotiView> _views = [];
    // Snapshots of _views, kept until the next registration change. Microtasks,
    // frame requests and scroll traces read them several times a frame; each
    // read used to copy (and for views, sort) the registrations. Read under _gate.
    private DorotiView[]? _registeredViews;
    private IReadOnlyList<DorotiView>? _orderedViews;
    private DorotiView[] RegisteredViews => _registeredViews ??= _views.Values.ToArray();
    private readonly DartMicrotaskQueue _microtasks = new();
    private CancellationTokenSource _callbackLifetime = new();
    private readonly DorotiFrameTrace _frameTrace = new();
    private readonly IDartPerformanceModeCapability? _performanceModeCapability;
    private readonly TimeProvider _timeProvider;
    private readonly Func<Action, bool> _postMicrotask;
    private readonly HashSet<Guid> _backgroundIsolates = [];
    private ChannelBuffers? _channelBuffers;
    private readonly AsyncLocal<DorotiView?> _invocationView = new();
    /// <summary>The explicitly scoped callback/build owner, without selecting an implicit view.</summary>
    public DorotiView? CurrentInvocationView => _invocationView.Value;
    private AccessibilityFeatures _accessibilityFeatures = new(
        false,
        false,
        false,
        false,
        false,
        false,
        false
    );
    private long _frameNumber;
    private long _frameTransactionNumber;
    private int _dispatchDepth;
    private bool _disposed;

    private readonly IDorotiApplicationDispatcher? _applicationDispatcher;
    public PlatformDispatcher(IDartPerformanceModeCapability? performanceModeCapability = null,
        IDorotiApplicationDispatcher? applicationDispatcher = null, Guid? applicationId = null)
    {
        _performanceModeCapability = performanceModeCapability;
        _applicationDispatcher = applicationDispatcher;
        ApplicationId = applicationId ?? Guid.NewGuid();
        _timeProvider = DorotiExecutionContext.TimeProvider;
        _postMicrotask = EnqueueMicrotask;
    }

    /// <summary>
    /// The dispatcher active for the current managed execution context. Hosts and
    /// framework bindings should enter a scope instead of replacing process-global state.
    /// </summary>
    public static PlatformDispatcher instance =>
        ActiveDispatcher.Value
        ?? throw new DorotiCapabilityException(
            DorotiCapabilityIds.DartPerformanceMode,
            null,
            DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.instance"),
            "no dispatcher is active in the current execution context"
        );

    internal static PlatformDispatcher? current => ActiveDispatcher.Value;

    public Guid ApplicationId { get; }
    private long _nextViewGeneration;
    private long _nextPointer;
    public DorotiFrameTrace frameTrace => _frameTrace;
    public long CurrentFrameNumber => Volatile.Read(ref _frameNumber);

    public IDisposable EnterScope() => EnterScope(_callbackLifetime.Token);

    private IDisposable EnterScope(CancellationToken callbackLifetime)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_applicationDispatcher?.HasThreadAccess == false)
            throw new InvalidOperationException("Framework access requires its application owner. Enqueue typed asynchronous work before entering the view scope.");
        var previous = ActiveDispatcher.Value;
        ActiveDispatcher.Value = this;
        return new DispatcherScope(
            previous,
            DorotiExecutionContext.EnterDispatcher(_postMicrotask, callbackLifetime),
            DorotiExecutionContext.EnterTimeProvider(_timeProvider)
        );
    }

    private bool EnqueueMicrotask(Action callback)
    {
        DorotiView[] registered;
        lock (_gate)
        {
            // A Dart timer can race the final framework unmount. Its captured
            // scheduler belongs to this dispatcher, so callbacks arriving after
            // disposal/detach must not escape on a ThreadPool thread or revive a
            // closed view.
            if (_disposed || _views.Count == 0)
            {
                return false;
            }

            _microtasks.enqueue(callback);
            if (Volatile.Read(ref _dispatchDepth) != 0)
            {
                return true;
            }

            registered = RegisteredViews;
        }
        if (_applicationDispatcher is not null)
        {
            _ = DrainApplicationMicrotasksAsync();
            return true;
        }
        foreach (var view in registered)
        {
            view.ScheduleFrame(DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.microtask"));
        }
        return true;
    }
    private async Task DrainApplicationMicrotasksAsync()
    {
        try
        {
            await _applicationDispatcher!.InvokeAsync(() =>
            {
                lock (_dispatchGate)
                {
                    if (_disposed) return;
                    using var scope = EnterScope();
                    DispatchAndDrainMicrotasks(() => { });
                }
            }, _callbackLifetime.Token);
        }
        catch (OperationCanceledException) when (_callbackLifetime.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (_disposed) { }
        catch (Exception error) { UnhandledOwnerCallback?.Invoke(error); }
    }

    /// <summary>Whether the host provides optional Dart VM performance hints.</summary>
    public bool supportsDartPerformanceMode => _performanceModeCapability is not null;

    public void requestDartPerformanceMode(DartPerformanceMode mode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_performanceModeCapability is null)
        {
            throw new DorotiCapabilityException(
                DorotiCapabilityIds.DartPerformanceMode,
                null,
                DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.requestDartPerformanceMode"),
                "the active host did not register it"
            );
        }
        _performanceModeCapability.Request(mode);
    }

    public void scheduleFrame()
    {
        DorotiView[] registered;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            registered = RegisteredViews;
        }
        if (registered.Length == 0)
        {
            throw new DorotiCapabilityException(
                DorotiCapabilityIds.ViewFrameDispatch,
                null,
                DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.scheduleFrame"),
                "no Flutter view is registered"
            );
        }
        foreach (var view in registered)
        {
            view.ScheduleFrame(
                DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.scheduleFrame")
            );
        }
    }

    public void scheduleWarmUpFrame(Action beginFrame, Action drawFrame)
    {
        ArgumentNullException.ThrowIfNull(beginFrame);
        ArgumentNullException.ThrowIfNull(drawFrame);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var registeredViews = views;
        if (registeredViews.Count == 0)
        {
            lock (_dispatchGate)
            {
                using var scope = EnterScope();
                DispatchAndDrainMicrotasks(() => DorotiCleanup.Run(beginFrame, _microtasks.drain, drawFrame));
            }
            return;
        }
        var frameNumber = Interlocked.Increment(ref _frameNumber);
        var buildScopes = registeredViews
            .Select(view => view.EnterSceneBuildScope(view.CaptureViewEpoch(), frameNumber))
            .ToArray();
        try
        {
            DispatchWithEnvironment(registeredViews[0], () => DorotiCleanup.Run(
                beginFrame, _microtasks.drain,
                () => { if (!registeredViews[0].CallbackLifetime.IsCancellationRequested) drawFrame(); }));
        }
        finally
        {
            foreach (var scope in buildScopes.Reverse())
            {
                scope.Dispose();
            }
        }
    }

    public IReadOnlyList<DorotiView> views
    {
        get
        {
            lock (_gate)
            {
                return _orderedViews ??= Array.AsReadOnly(_views.Values.OrderBy(view => view.viewId).ToArray());
            }
        }
    }

    public AccessibilityFeatures accessibilityFeatures
    {
        get => configurationSnapshot?.accessibilityFeatures ?? _accessibilityFeatures;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (_accessibilityFeatures == value)
            {
                return;
            }

            _accessibilityFeatures = value;
            onAccessibilityFeaturesChanged?.Invoke();
        }
    }

    public DorotiView? implicitView
    {
        get
        {
            var current = views;
            return current.Count == 1 ? current[0] : null;
        }
    }
    public string defaultRouteName { get; set; } = "/";
    public bool brieflyShowPassword { get; set; } = true;
    private PlatformConfiguration? _configurationSnapshot;
    public PlatformConfiguration? configurationSnapshot =>
        PlatformEnvironmentContext.currentOrNull ?? _configurationSnapshot;
    public Action? onLocaleChanged { get; set; }
    public IReadOnlyList<Locale> locales => configurationSnapshot?.locales ?? [];
    public Brightness platformBrightness =>
        configurationSnapshot?.platformBrightness ?? Brightness.light;
    public bool alwaysUse24HourFormat => configurationSnapshot?.alwaysUse24HourFormat ?? false;
    public bool nativeSpellCheckServiceDefined =>
        configurationSnapshot?.nativeSpellCheckServiceDefined ?? false;
    public double textScaleFactor => configurationSnapshot?.textScaleFactor ?? 1.0;
    public bool supportsShowingSystemContextMenu =>
        configurationSnapshot?.supportsShowingSystemContextMenu ?? false;
    public double? lineHeightScaleFactorOverride =>
        configurationSnapshot?.lineHeightScaleFactorOverride;
    public double? letterSpacingOverride => configurationSnapshot?.letterSpacingOverride;
    public double? wordSpacingOverride => configurationSnapshot?.wordSpacingOverride;
    public double? paragraphSpacingOverride => configurationSnapshot?.paragraphSpacingOverride;
    public FrameData frameData => new(Volatile.Read(ref _frameNumber));

    private Locale? _applicationLocale;

    public void setApplicationLocale(Locale locale) => setApplicationLocale(locale, CurrentInvocationView);

    public void setApplicationLocale(Locale locale, DorotiView? view)
    {
        if (view is null) _applicationLocale = locale;
        else view.ApplicationLocale = locale;
    }

    public Locale? applicationLocale =>
        (CurrentInvocationView ?? implicitView)?.ApplicationLocale ?? _applicationLocale;

    public Locale? computePlatformResolvedLocale(List<Locale> supportedLocales)
    {
        ArgumentNullException.ThrowIfNull(supportedLocales);
        if (supportedLocales.Count == 0) return null;
        var supported = supportedLocales.Select(locale => locale.normalized()).ToArray();
        foreach (var preferred in locales)
        {
            var exact = supported.FirstOrDefault(candidate => candidate == preferred);
            if (exact != default)
            {
                return exact;
            }

            var language = supported.FirstOrDefault(candidate =>
                string.Equals(
                    candidate.languageCode,
                    preferred.languageCode,
                    StringComparison.OrdinalIgnoreCase
                )
            );
            if (language != default)
            {
                return language;
            }
        }
        return supported[0];
    }

    public double scaleFontSize(double unscaledFontSize)
    {
        if (!double.IsFinite(unscaledFontSize) || unscaledFontSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unscaledFontSize));
        }
        return configurationSnapshot?.fontSizeScaler?.Invoke(unscaledFontSize)
            ?? (unscaledFontSize * textScaleFactor);
    }

    public DorotiView? view(long id)
    {
        lock (_gate)
        {
            return id >= 0 && _views.TryGetValue(checked((ulong)id), out var result)
                ? result
                : null;
        }
    }

    public void requestViewFocusChange(
        long viewId,
        ViewFocusState state,
        ViewFocusDirection direction
    )
    {
        var target =
            view(viewId)
            ?? throw new ArgumentOutOfRangeException(
                nameof(viewId),
                viewId,
                "Unknown Flutter view."
            );
        target.requestFocusChange(state, direction);
    }

    public Action<DorotiView>? onMetricsChanged { get; set; }

    public Action? onTextScaleFactorChanged { get; set; }

    public Action? onPlatformBrightnessChanged { get; set; }

    public bool semanticsEnabled => views.Any(view => view.semanticsEnabled);

    public Action? semanticsEnabledChanged { get; set; }

    public Action? onSemanticsEnabledChanged
    {
        get => semanticsEnabledChanged;
        set => semanticsEnabledChanged = value;
    }

    public Action? onAccessibilityFeaturesChanged { get; set; }

    public void addSemanticsEnabledListener(Action listener) => semanticsEnabledChanged += listener;

    public void removeSemanticsEnabledListener(Action listener) =>
        semanticsEnabledChanged -= listener;

    public Action<DorotiView, AppLifecycleState>? onAppLifecycleStateChanged { get; set; }

    public event Action<DorotiView, AppLifecycleState>? lifecycleChanged;

    public Action<Duration>? onBeginFrame { get; set; }

    public Action? onDrawFrame { get; set; }

    public Action<List<FrameTiming>>? onReportTimings { get; set; }

    /// <summary>Framework-side frame listeners. Concrete hosts only raise the Doroti UI callbacks.</summary>
    public event Action<DorotiView, TimeSpan>? beginFrame;

    public event Action<DorotiView>? drawFrame;

    public Action<DorotiView, PointerDataPacket>? onPointerDataPacket { get; set; }

    /// <summary>Doroti UI PlatformDispatcher.onHitTest — framework hit-test callback for platform views.</summary>
    public Func<HitTestRequest, HitTestResponse>? onHitTest { get; set; }

    public Func<KeyData, bool>? onKeyData { get; set; }

    public event Action<DorotiView, KeyData>? keyData;

    public Action<DorotiView, RawFocusData>? onFocusData { get; set; }

    public event Action<DorotiView, RawFocusData>? focusData;

    public Action<DorotiView>? onViewFocusChanged { get; set; }
    public Action<ViewFocusEvent>? onViewFocusChange { get; set; }

    public string? initialLifecycleState
    {
        get
        {
            lock (_gate)
            {
                var state = _views
                    .Values.OrderBy(view => view.viewId)
                    .FirstOrDefault()
                    ?.metrics.lifecycleState;
                return state is { } initial ? $"AppLifecycleState.{initial}" : null;
            }
        }
    }

    public ChannelBuffers channelBuffers => _channelBuffers ??= new(RequireMessagingView);

    public void registerBackgroundIsolate(RootIsolateToken token)
    {
        ArgumentNullException.ThrowIfNull(token);
        lock (_gate)
        {
            _backgroundIsolates.Add(token.Value);
        }
    }

    public async void sendPlatformMessage(
        string channel,
        ByteData? data,
        Action<ByteData?>? callback
    )
    {
        var response = await RequireMessagingView()
            .SendPlatformMessageAsync(
                channel,
                data?.asMemory(),
                DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.sendPlatformMessage")
            );
        callback?.Invoke(response is null ? null : (ByteData)response.Value);
    }

    public async void sendPortPlatformMessage(
        string channel,
        ByteData? data,
        long identifier,
        SendPort sendPort
    )
    {
        ArgumentNullException.ThrowIfNull(sendPort);
        var response = await RequireMessagingView()
            .SendPlatformMessageAsync(
                channel,
                data?.asMemory(),
                DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.sendPortPlatformMessage")
            );
        sendPort.send(
            new List<object?>
            {
                identifier,
                response is null ? null : new Uint8List(response.Value.ToArray()),
            }
        );
    }

    public Action<DorotiView, PlatformConfiguration>? onPlatformConfigurationChanged { get; set; }

    public Action<SemanticsActionEvent>? onSemanticsActionEvent { get; set; }

    public void setSemanticsTreeEnabled(bool enabled)
    {
        DorotiView[] registered;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            registered = RegisteredViews;
        }
        foreach (var view in registered)
        {
            view.SetSemanticsTreeEnabled(
                enabled,
                DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.setSemanticsTreeEnabled")
            );
        }
    }

    public DorotiView RegisterView(ulong viewId, DorotiViewCapabilities capabilities, long generation = 0)
    {
        if (viewId == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(viewId),
                "A Flutter view id must be non-zero."
            );
        }
        ArgumentNullException.ThrowIfNull(capabilities);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_views.ContainsKey(viewId))
            {
                throw new InvalidOperationException(
                    $"Flutter view {viewId} is already registered."
                );
            }
            capabilities.Seal();
            if (_callbackLifetime.IsCancellationRequested)
            {
                _callbackLifetime = new CancellationTokenSource();
            }
            DorotiView view;
            try
            {
                if (generation == 0) generation = _nextViewGeneration + 1;
                if (generation <= _nextViewGeneration) throw new InvalidOperationException("A view incarnation must advance the application generation.");
                _nextViewGeneration = generation;
                view = new DorotiView(this, viewId, capabilities, generation);
            }
            catch
            {
                // Application coordinators must drain native consumers before releasing these registrations.
                if (!capabilities.HasApplicationLifetime) capabilities.Dispose();
                throw;
            }
            _views.Add(viewId, view);
            _registeredViews = null;
            _orderedViews = null;
            _configurationSnapshot ??= view.environmentConfiguration;
            return view;
        }
    }

    public DorotiView GetView(ulong viewId, DorotiUiInvocation invocation)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_views.TryGetValue(viewId, out var view))
            {
                return view;
            }
        }
        throw new DorotiCapabilityException(
            DorotiCapabilityIds.ViewLifecycleMetrics,
            viewId,
            invocation,
            "the view is not registered or has already shut down"
        );
    }

    internal void Remove(DorotiView view)
    {
        lock (_gate)
        {
            if (_views.TryGetValue(view.viewId, out var current) && ReferenceEquals(current, view))
            {
                _views.Remove(view.viewId);
                _registeredViews = null;
                _orderedViews = null;
                if (_views.Count == 0)
                {
                    _callbackLifetime.Cancel();
                    _microtasks.clear();
                }
            }
        }
    }

    internal void DispatchMetrics(DorotiView view)
    {
        frameTrace.Record(DorotiFramePhase.metrics, view.viewId, DorotiFrameClock.Now);
        DispatchWithEnvironment(view, () => onMetricsChanged?.Invoke(view));
    }

    internal void DispatchLifecycle(DorotiView view, AppLifecycleState state) =>
        DispatchWithEnvironment(
            view,
            () =>
            {
                onAppLifecycleStateChanged?.Invoke(view, state);
                lifecycleChanged?.Invoke(view, state);
            }
        );

    /// <summary>One gesture arena serves all views, so no two of them may use the same number.</summary>
    internal ulong NextPointerIdentifier() => (ulong)Interlocked.Increment(ref _nextPointer);

    internal void DispatchPointer(DorotiView view, PointerDataPacket packet) =>
        DispatchWithEnvironment(view, () => onPointerDataPacket?.Invoke(view, packet));

    internal void DispatchKey(DorotiView view, KeyData data) =>
        DispatchWithEnvironment(
            view,
            () =>
            {
                onKeyData?.Invoke(data);
                keyData?.Invoke(view, data);
            }
        );

    internal void DispatchFocus(DorotiView view, RawFocusData data)
    {
        DispatchWithEnvironment(
            view,
            () =>
            {
                onFocusData?.Invoke(view, data);
                focusData?.Invoke(view, data);
                onViewFocusChanged?.Invoke(view);
                onViewFocusChange?.Invoke(new ViewFocusEvent(view.viewId, data.isFocused));
            }
        );
    }

    internal void DispatchPlatformConfiguration(
        DorotiView view,
        PlatformConfiguration configuration,
        PlatformConfiguration? previous
    )
    {
        _configurationSnapshot = configuration;
        DispatchWithEnvironment(
            view,
            () =>
            {
                onPlatformConfigurationChanged?.Invoke(view, configuration);
                if (
                    previous?.textScaleFactor != configuration.textScaleFactor
                    || previous?.fontSizeScaler != configuration.fontSizeScaler
                )
                {
                    onTextScaleFactorChanged?.Invoke();
                }

                if (previous?.platformBrightness != configuration.platformBrightness)
                {
                    onPlatformBrightnessChanged?.Invoke();
                }

                if (previous is null || !previous.locales.SequenceEqual(configuration.locales))
                {
                    onLocaleChanged?.Invoke();
                }

                if (previous?.accessibilityFeatures != configuration.accessibilityFeatures)
                {
                    onAccessibilityFeaturesChanged?.Invoke();
                }
            }
        );
    }

    internal void DispatchSemanticsAction(DorotiView view, SemanticsActionEvent action) =>
        DispatchWithEnvironment(view, () => onSemanticsActionEvent?.Invoke(action));

    internal void DispatchFrame(
        DorotiView view,
        TimeSpan timestamp,
        DorotiViewEpoch requestedEpoch,
        DorotiFrameTransaction? transaction = null
    )
    {
        DispatchWithEnvironment(
            view,
            () =>
            {
                transaction?.DeliverMetrics(requestedEpoch);
                var frameNumber = Interlocked.Increment(ref _frameNumber);
                using var buildScope = view.EnterSceneBuildScope(
                    requestedEpoch,
                    frameNumber,
                    transaction
                );
                _frameTrace.Record(DorotiFramePhase.beginFrame, view.viewId, timestamp);
                // Keep the build transaction and owner scope active while the
                // transient callbacks' microtasks update this frame's state.
                // Draw also unwinds SchedulerBinding's phase after a failing
                // begin observer or microtask; preserve every failure for the host.
                DorotiCleanup.Run(
                    () => onBeginFrame?.Invoke(timestamp),
                    () => beginFrame?.Invoke(view, timestamp),
                    _microtasks.drain,
                    () => { if (!view.CallbackLifetime.IsCancellationRequested) onDrawFrame?.Invoke(); },
                    () => { if (!view.CallbackLifetime.IsCancellationRequested) drawFrame?.Invoke(view); }
                );
                _frameTrace.Record(DorotiFramePhase.drawFrame, view.viewId, DorotiFrameClock.Now);
            }
        );
    }

    internal long NextFrameTransactionId() => Interlocked.Increment(ref _frameTransactionNumber);

    /// <summary>Runs application-owned work even after its originating view has closed.
    /// View-specific input and rendering must use DorotiView.DispatchPlatformEventAsync.</summary>
    public async ValueTask DispatchApplicationEventAsync(Action callback, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callback);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _callbackLifetime.Token);
        linked.Token.ThrowIfCancellationRequested();
        void Dispatch()
        {
            lock (_dispatchGate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                using var scope = EnterScope();
                var previous = _invocationView.Value;
                _invocationView.Value = null;
                try { DispatchAndDrainMicrotasks(callback); }
                finally { _invocationView.Value = previous; }
            }
        }
        if (_applicationDispatcher is null) Dispatch();
        else await _applicationDispatcher.InvokeAsync(Dispatch, linked.Token);
    }

    internal async ValueTask DispatchPlatformEventAsync(DorotiView view, Action callback, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, view.CallbackLifetime);
        linked.Token.ThrowIfCancellationRequested();
        if (_applicationDispatcher is null)
        {
            DispatchWithEnvironment(view, callback);
            return;
        }
        await _applicationDispatcher.InvokeAsync(() => DispatchWithEnvironment(view, callback), linked.Token);
    }

    public event Action<Exception>? UnhandledOwnerCallback;
    /// <summary>Typed application-owned font invalidation; providers do not encode a platform channel message.</summary>
    public event Action? FontsChanged;
    public ValueTask NotifyFontsChangedAsync(CancellationToken cancellationToken = default) =>
        DispatchApplicationEventAsync(() => FontsChanged?.Invoke(), cancellationToken);

    private async Task DeliverOwnerCallbackAsync(DorotiView view, Action callback)
    {
        try { await DispatchPlatformEventAsync(view, callback, view.InvocationLifetime); }
        catch (OperationCanceledException) when (view.InvocationLifetime.IsCancellationRequested) { }
        catch (Exception error) { UnhandledOwnerCallback?.Invoke(error); }
    }

    internal void DispatchWithEnvironment(DorotiView view, Action callback)
    {
        if (_applicationDispatcher?.HasThreadAccess == false)
        {
            _ = DeliverOwnerCallbackAsync(view, callback);
            return;
        }
        // A Flutter isolate has one event loop. Android delivers TextureView
        // paints on its GL thread while touch, semantics, and lifecycle events
        // arrive on the UI thread, so serialize their framework callbacks here.
        // The monitor is reentrant for nested framework dispatch on one thread.
        lock (_dispatchGate)
        {
            lock (_gate)
            {
                if (_disposed || view.CallbackLifetime.IsCancellationRequested ||
                    !_views.TryGetValue(view.viewId, out var current) || !ReferenceEquals(current, view)) return;
            }
            using var dispatcherScope = EnterScope();
            using var invocationScope = EnterViewScope(view);
            using var viewScope = DorotiExecutionContext.EnterDispatcher(
                _postMicrotask,
                view.CallbackLifetime
            );
            if (view.environmentConfiguration is { } configuration)
            {
                using var environmentScope = PlatformEnvironmentContext.Enter(configuration);
                DispatchAndDrainMicrotasks(callback);
                return;
            }
            DispatchAndDrainMicrotasks(callback);
        }
    }

    private void DispatchAndDrainMicrotasks(Action callback)
    {
        _dispatchDepth++;
        try
        {
            callback();
        }
        finally
        {
            try
            {
                if (_dispatchDepth == 1)
                {
                    _microtasks.drain();
                }
            }
            finally
            {
                _dispatchDepth--;
            }
        }
    }

    /// <summary>
    /// Runs framework work that no host event started, such as unmounting a view, as one event: its
    /// microtasks wait until it is over. An error in one of them is reported and stops nothing else.
    /// </summary>
    internal void RunAsEvent(Action callback)
    {
        lock (_dispatchGate)
        {
            _dispatchDepth++;
            try { callback(); }
            finally
            {
                try
                {
                    while (_dispatchDepth == 1 && _microtasks.count != 0)
                    {
                        try { _microtasks.drain(); }
                        catch (Exception error) { UnhandledOwnerCallback?.Invoke(error); }
                    }
                }
                finally { _dispatchDepth--; }
            }
        }
    }

    internal IDisposable EnterViewScope(DorotiView view)
    {
        ObjectDisposedException.ThrowIf(view.CallbackLifetime.IsCancellationRequested, view);
        // Enter the final view lifetime directly. Temporarily entering the
        // application lifetime would replace the callback context twice for
        // every nested component build and defeat equivalent-scope reuse.
        var dispatcherScope = EnterScope(view.CallbackLifetime);
        var previous = _invocationView.Value;
        _invocationView.Value = view;
        var environmentScope = view.environmentConfiguration is { } configuration
            ? PlatformEnvironmentContext.Enter(configuration) : null;
        return new ViewInvocationScope(this, previous, dispatcherScope, environmentScope);
    }

    private sealed class ViewInvocationScope(PlatformDispatcher dispatcher, DorotiView? previous,
        IDisposable dispatcherScope, IDisposable? environmentScope) : IDisposable
    {
        private int _disposed;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            dispatcher._invocationView.Value = previous;
            DorotiCleanup.Dispose(environmentScope, dispatcherScope);
        }
    }

    public DorotiView RequireInvocationView(DorotiUiInvocation invocation)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_invocationView.Value is { } selected)
            {
                if (_views.TryGetValue(selected.viewId, out var current) && ReferenceEquals(selected, current)) return selected;
                throw new DorotiCapabilityException(DorotiCapabilityIds.PlatformMessaging, selected.viewId, invocation,
                    "the explicit invocation owner has been detached");
            }
            if (_views.Count == 1) return _views.Values.Single();
        }
        throw new DorotiCapabilityException(DorotiCapabilityIds.PlatformMessaging, null, invocation,
            "multi-view operations require an explicit originating view scope");
    }

    private DorotiView RequireMessagingView() =>
        RequireInvocationView(DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.platformMessaging"));

    internal ValueTask<ReadOnlyMemory<byte>> LoadApplicationResourceAsync(
        string key,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var view = RequireMessagingView();
        return view.RequireCapability<IApplicationResourceHostCapability>(
                DorotiCapabilityIds.ApplicationResources,
                invocation
            )
            .LoadAsync(key, cancellationToken);
    }

    public void Dispose()
    {
        DorotiView[] viewsToDispose;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            viewsToDispose = _views.Values.ToArray();
            _views.Clear();
            _registeredViews = null;
            _orderedViews = null;
            _microtasks.clear();
        }
        DorotiCleanup.Run([_callbackLifetime.Cancel, ..viewsToDispose.Select<DorotiView, Action>(view => view.DisposeFromDispatcher)]);
    }

    private sealed class DispatcherScope(
        PlatformDispatcher? previous,
        IDisposable microtaskSchedulerScope,
        IDisposable timeProviderScope
    ) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                microtaskSchedulerScope.Dispose();
                timeProviderScope.Dispose();
            }
            finally
            {
                ActiveDispatcher.Value = previous;
            }
        }
    }
}

public readonly record struct FrameData(long frameNumber);

public enum DartPerformanceMode
{
    balanced,
    latency,
    throughput,
    memory,
}

public sealed class DorotiView : IDisposable
{
    private readonly PlatformDispatcher _dispatcher;
    private readonly DorotiViewCapabilities _capabilities;
    private readonly IViewHostCapability _viewHost;
    private readonly IInputHostCapability? _inputHost;
    private readonly IPlatformEnvironmentHostCapability? _environmentHost;
    private readonly ISemanticsHostCapability? _semanticsHost;
    private readonly AsyncLocal<DorotiSceneBuildToken?> _activeBuildToken = new();
    private readonly AsyncLocal<DorotiFrameTransaction?> _activeFrameTransaction = new();
    private readonly CancellationTokenSource _callbackLifetime = new();
    private readonly PointerContacts _pointerContacts = new();
    private bool _disposed;
    private ViewMetrics _metrics;
    private PlatformConfiguration? _environmentConfiguration;

    internal DorotiView(
        PlatformDispatcher dispatcher,
        ulong viewId,
        DorotiViewCapabilities capabilities,
        long generation
    )
    {
        SceneOwner = new(dispatcher.ApplicationId, viewId, generation);
        _dispatcher = dispatcher;
        this.viewId = viewId;
        _capabilities = capabilities;
        _viewHost = capabilities.Require<IViewHostCapability>(
            viewId,
            DorotiCapabilityIds.ViewLifecycleMetrics,
            DorotiUiInvocation.Managed("Doroti.Ui#DorotiView")
        );
        try
        {
            _metrics = _viewHost.Metrics.Validate();
            if (capabilities.RegisteredIds.Contains(DorotiCapabilityIds.GraphicsScene, StringComparer.Ordinal))
                capabilities.Require<ISceneHostCapability>(viewId, DorotiCapabilityIds.GraphicsScene, new("bind-scene-owner"))
                    .BindOwner(SceneOwner);
            _viewHost.MetricsChanged += HandleMetricsChanged;
            _viewHost.LifecycleChanged += HandleLifecycleChanged;
            _viewHost.CloseRequested += HandleCloseRequested;
            _viewHost.Closed += HandleClosed;
            if (
                capabilities.RegisteredIds.Contains(
                    DorotiCapabilityIds.InputEvents,
                    StringComparer.Ordinal
                )
            )
            {
                _inputHost = capabilities.Require<IInputHostCapability>(
                    viewId,
                    DorotiCapabilityIds.InputEvents,
                    DorotiUiInvocation.Managed("Doroti.Ui#PointerDataPacket")
                );
                _inputHost.PointerData += HandlePointerData;
                _inputHost.KeyData += HandleKeyData;
                _inputHost.FocusData += HandleFocusData;
            }
            if (
                capabilities.RegisteredIds.Contains(
                    DorotiCapabilityIds.PlatformEnvironment,
                    StringComparer.Ordinal
                )
            )
            {
                _environmentHost = capabilities.Require<IPlatformEnvironmentHostCapability>(
                    viewId,
                    DorotiCapabilityIds.PlatformEnvironment,
                    DorotiUiInvocation.Managed("Doroti.Ui#PlatformConfiguration")
                );
                _environmentConfiguration = _environmentHost.Configuration.Snapshot();
                _environmentHost.ConfigurationChanged += HandlePlatformConfigurationChanged;
            }
            if (
                capabilities.RegisteredIds.Contains(
                    DorotiCapabilityIds.AccessibilitySemantics,
                    StringComparer.Ordinal
                )
            )
            {
                _semanticsHost = capabilities.Require<ISemanticsHostCapability>(
                    viewId,
                    DorotiCapabilityIds.AccessibilitySemantics,
                    DorotiUiInvocation.Managed("Doroti.Ui#SemanticsUpdate")
                );
                _semanticsHost.Action += HandleSemanticsAction;
            }
        }
        catch (Exception setupError)
        {
            try
            {
                DorotiCleanup.Run(
                    () => { _viewHost.MetricsChanged -= HandleMetricsChanged; _viewHost.LifecycleChanged -= HandleLifecycleChanged;
                        _viewHost.CloseRequested -= HandleCloseRequested; _viewHost.Closed -= HandleClosed; },
                    () => { if (_inputHost is not null) { _inputHost.PointerData -= HandlePointerData;
                        _inputHost.KeyData -= HandleKeyData; _inputHost.FocusData -= HandleFocusData; } },
                    () => { if (_environmentHost is not null) _environmentHost.ConfigurationChanged -= HandlePlatformConfigurationChanged; },
                    () => { if (_semanticsHost is not null) _semanticsHost.Action -= HandleSemanticsAction; });
            }
            catch (Exception unsubscribeError) { throw new AggregateException(setupError, unsubscribeError); }
            throw;
        }
    }

    /// <summary>Selects this live view explicitly for callbacks and view-owned services.</summary>
    public DorotiSceneOwner SceneOwner { get; }
    public IDisposable EnterInvocationScope() => _dispatcher.EnterViewScope(this);

    public ulong viewId { get; }
    internal CancellationToken CallbackLifetime => _callbackLifetime.Token;
    public CancellationToken InvocationLifetime => _callbackLifetime.Token;
    /// <summary>Provider shutdown must quiesce callbacks, then wait for actual typed invocation completion.</summary>
    public ValueTask DrainInvocationsAsync(CancellationToken cancellationToken = default) => new(_capabilities.WaitForInvocationDrainAsync().WaitAsync(cancellationToken));

    public async ValueTask<TResult> InvokeManagedPluginAsync<TRequest, TResult>(string pluginId, TRequest request,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var invocation = DorotiUiInvocation.Managed("Doroti.Ui#managed-plugin");
        using var lease = _capabilities.Acquire<IDorotiManagedPluginInvoker>(viewId, DorotiCapabilityIds.ManagedPlugins, invocation);
        return await lease.Value.InvokeAsync<TRequest, TResult>(this, pluginId, request, invocation, cancellationToken);
    }
    /// <summary>Bounded application trace; entries preserve their view/frame identity.</summary>
    public DorotiFrameTrace FrameTrace => _dispatcher.frameTrace;

    public string targetIdentity => _capabilities.TargetIdentity;
    public string? hostDisplayName => _capabilities.HostDisplayName;

    public IReadOnlyCollection<string> registeredCapabilityIds => _capabilities.RegisteredIds;

    public IApplicationNavigationHostCapability? applicationNavigation =>
        registeredCapabilityIds.Contains(DorotiCapabilityIds.ApplicationNavigation)
            ? RequireCapability<IApplicationNavigationHostCapability>(DorotiCapabilityIds.ApplicationNavigation,
                DorotiUiInvocation.Managed("Doroti.Ui#DorotiView.applicationNavigation")) : null;

    /// <summary>Enters this view's platform environment for an externally initiated framework callback.</summary>
    public IDisposable EnterPlatformEnvironmentScope()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_environmentHost is null)
        {
            throw new DorotiCapabilityException(
                DorotiCapabilityIds.PlatformEnvironment,
                viewId,
                DorotiUiInvocation.Managed("Doroti.Ui#DorotiView.EnterPlatformEnvironmentScope"),
                "the active host did not register it",
                targetIdentity
            );
        }
        return PlatformEnvironmentContext.Enter(_environmentConfiguration!);
    }

    /// <summary>
    /// Runs a native host callback as one isolate event, including environment
    /// setup, cross-thread serialization, and the trailing Dart microtask drain.
    /// </summary>
    public void DispatchPlatformEvent(Action callback)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(callback);
        _dispatcher.DispatchWithEnvironment(this, callback);
    }

    /// <summary>Enqueues one typed platform callback on the application owner;
    /// completion/exception/cancellation are returned to the caller exactly once.</summary>
    public ValueTask DispatchPlatformEventAsync(Action callback, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(callback);
        return _dispatcher.DispatchPlatformEventAsync(this, callback, cancellationToken);
    }

    internal void requestFocusChange(ViewFocusState state, ViewFocusDirection direction)
    {
        if (_inputHost is IViewFocusRequestCapability capability)
        {
            capability.RequestFocus(state, direction);
            return;
        }
        throw new DorotiCapabilityException(
            DorotiCapabilityIds.InputEvents,
            viewId,
            DorotiUiInvocation.Managed("Doroti.Ui#PlatformDispatcher.requestViewFocusChange"),
            "the active input host does not support outbound view-focus requests"
        );
    }

    public double devicePixelRatio => metrics.devicePixelRatio;

    public Size physicalSize => metrics.physicalSize;

    public ViewConstraints physicalConstraints => ViewConstraints.tight(metrics.physicalSize);

    public ViewPadding padding => metrics.padding;
    public ViewPadding viewPadding => metrics.viewPadding;
    public ViewPadding viewInsets => metrics.viewInsets;
    public ViewPadding systemGestureInsets => metrics.systemGestureInsets;

    public IReadOnlyList<DisplayFeature> displayFeatures
    {
        get => metrics.displayFeatures;
        set => HandleMetricsChanged(metrics with { displayFeatures = value });
    }

    public DisplayCornerRadii? displayCornerRadii
    {
        get => metrics.displayCornerRadii;
        set => HandleMetricsChanged(metrics with { displayCornerRadii = value });
    }

    internal bool semanticsEnabled => _semanticsHost is not null;
    public bool coalesceSemanticsGeometryDuringActiveMetrics =>
        _semanticsHost?.CoalesceGeometryDuringActiveMetrics == true;
    public bool coalesceSemanticsScrollOffsetsDuringActiveScroll =>
        _semanticsHost?.CoalesceScrollOffsetsDuringActiveScroll == true;

    public PlatformDispatcher platformDispatcher => _dispatcher;

    public GestureSettings gestureSettings
    {
        get => metrics.gestureSettings;
        set => HandleMetricsChanged(metrics with { gestureSettings = value });
    }

    public ViewMetrics metrics
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return Volatile.Read(ref _metrics);
        }
    }

    /// <summary>Uses this view's exact epoch even when another view triggered the shared framework frame.</summary>
    public IDisposable EnterSceneSubmissionScope() => EnterSceneBuildScope(
        _activeBuildToken.Value?.ViewEpoch ?? CaptureViewEpoch(),
        _activeBuildToken.Value?.FrameworkFrameNumber ?? _dispatcher.CurrentFrameNumber,
        _activeFrameTransaction.Value);

    internal DorotiViewEpoch CaptureViewEpoch()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _viewHost.ViewEpoch;
    }

    internal IDisposable EnterSceneBuildScope(
        DorotiViewEpoch epoch,
        long frameNumber,
        DorotiFrameTransaction? transaction = null
    )
    {
        ArgumentNullException.ThrowIfNull(epoch);
        if (epoch.ViewId != viewId)
        {
            throw new InvalidOperationException(
                $"View epoch {epoch.ViewId} cannot build a scene for view {viewId}."
            );
        }

        var previous = _activeBuildToken.Value;
        var previousTransaction = _activeFrameTransaction.Value;
        _activeBuildToken.Value = new(epoch, frameNumber, 0, 0, SceneOwner);
        _activeFrameTransaction.Value = transaction;
        return new SceneBuildScope(this, previous, previousTransaction);
    }

    public PlatformConfiguration platformConfiguration =>
        _environmentConfiguration
        ?? throw new DorotiCapabilityException(
            DorotiCapabilityIds.PlatformEnvironment,
            viewId,
            DorotiUiInvocation.Managed("Doroti.Ui#PlatformConfiguration"),
            "the active host did not register it"
        );

    public PlatformConfiguration? environmentConfiguration => _environmentConfiguration;

    internal Locale? ApplicationLocale { get; set; }

    public void Show()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _viewHost.Show();
    }

    public void Resize(Size logicalSize)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!logicalSize.IsFinite || logicalSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(logicalSize));
        }
        _viewHost.Resize(logicalSize);
    }

    public void ScheduleFrame(DorotiUiInvocation invocation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var frameHost = _capabilities.Require<IFrameHostCapability>(
            viewId,
            DorotiCapabilityIds.ViewFrameDispatch,
            invocation
        );
        _dispatcher.frameTrace.Record(
            DorotiFramePhase.scheduleFrame,
            viewId,
            DorotiFrameClock.Now,
            reason: invocation.ElementId
        );
        var requestedEpoch = CaptureViewEpoch();
        if (frameHost is ILatestMetricsFrameHostCapability latestMetricsFrameHost)
        {
            latestMetricsFrameHost.ScheduleFrame(
                requestedEpoch,
                (timestamp, admittedEpoch) =>
                    _dispatcher.DispatchFrame(this, timestamp, admittedEpoch)
            );
        }
        else if (frameHost is IExactFrameHostCapability exactFrameHost)
        {
            exactFrameHost.ScheduleFrame(
                requestedEpoch,
                timestamp => _dispatcher.DispatchFrame(this, timestamp, requestedEpoch)
            );
        }
        else
        {
            frameHost.ScheduleFrame(timestamp =>
                _dispatcher.DispatchFrame(this, timestamp, requestedEpoch)
            );
        }
    }

    /// <summary>
    /// Dispatches one opt-in exact frame request using the supplied immutable
    /// epoch. The caller may wait on the returned transaction while the
    /// renderer and presenter advance it to a terminal state.
    /// </summary>
    public DorotiFrameTransaction RequestExactFrame(
        DorotiViewEpoch requestedEpoch,
        string visibleTargetIdentity,
        TimeSpan? timestamp = null
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(requestedEpoch);
        if (requestedEpoch.ViewId != viewId)
        {
            throw new InvalidOperationException(
                $"View epoch {requestedEpoch.ViewId} cannot request a frame for view {viewId}."
            );
        }

        var target = new DorotiResizeEpoch(
            requestedEpoch.ResizeTargetGeneration,
            requestedEpoch.LogicalWidth,
            requestedEpoch.LogicalHeight,
            requestedEpoch.PhysicalWidth,
            requestedEpoch.PhysicalHeight,
            requestedEpoch.DeviceScaleX,
            requestedEpoch.DeviceScaleY,
            requestedEpoch.TimestampMicroseconds
        );
        var transaction = new DorotiFrameTransaction(
            _dispatcher.NextFrameTransactionId(),
            target,
            visibleTargetIdentity
        );
        try
        {
            _dispatcher.DispatchFrame(
                this,
                timestamp ?? DorotiFrameClock.Now,
                requestedEpoch,
                transaction
            );
        }
        catch (Exception exception)
        {
            transaction.TryComplete(
                DorotiFrameTerminal.failed,
                $"exact frame dispatch failed: {exception.Message}"
            );
            throw;
        }
        return transaction;
    }

    public static Task<DorotiFrameTransactionSnapshot> WaitForExactFrameAsync(
        DorotiFrameTransaction transaction,
        TimeSpan timeout,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(transaction);
        if (timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        return transaction.Completion.WaitAsync(
            timeout,
            DorotiExecutionContext.TimeProvider,
            cancellationToken
        );
    }

    public async ValueTask<ReadOnlyMemory<byte>?> SendPlatformMessageAsync(
        string channel,
        ReadOnlyMemory<byte>? data,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    )
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return await _capabilities
            .Require<IPlatformMessageHostCapability>(
                viewId,
                DorotiCapabilityIds.PlatformMessaging,
                invocation
            )
            .SendAsync(channel, data, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Retains the registered service until its actual typed completion and rejects results after view cancellation.</summary>
    public async ValueTask<TResult> InvokeCapabilityAsync<TCapability, TResult>(string id, DorotiUiInvocation invocation,
        Func<TCapability, CancellationToken, ValueTask<TResult>> operation, CancellationToken cancellationToken = default) where TCapability : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(operation);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, InvocationLifetime);
        using var lease = _capabilities.Acquire<TCapability>(viewId, id, invocation);
        var result = await operation(lease.Value, cancel.Token).ConfigureAwait(false);
        cancel.Token.ThrowIfCancellationRequested();
        return result;
    }
    public TCapability? GetCapabilityOrDefault<TCapability>(string id) where TCapability : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return registeredCapabilityIds.Contains(id) ? RequireCapability<TCapability>(id, DorotiUiInvocation.Managed("Doroti.Ui#capability-evaluation")) : null;
    }

    public TCapability RequireCapability<TCapability>(string id, DorotiUiInvocation invocation)
        where TCapability : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _capabilities.Require<TCapability>(viewId, id, invocation);
    }

    public void SubmitScene(Scene scene, DorotiUiInvocation invocation) =>
        SubmitScene(scene, null, invocation);

    private void SubmitScene(Scene scene, Size? rootPhysicalSize, DorotiUiInvocation invocation)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (scene.debugDisposed || scene.viewId != viewId)
        {
            throw new DorotiCapabilityException(
                DorotiCapabilityIds.GraphicsScene,
                viewId,
                invocation,
                scene.debugDisposed
                    ? "the scene is disposed"
                    : $"scene belongs to view {scene.viewId}"
            );
        }
        var token = _activeBuildToken.Value;
        if (token is not null)
        {
            var width = rootPhysicalSize is null
                ? token.ViewEpoch.PhysicalWidth
                : ToPhysicalDimension(rootPhysicalSize.width, nameof(rootPhysicalSize));
            var height = rootPhysicalSize is null
                ? token.ViewEpoch.PhysicalHeight
                : ToPhysicalDimension(rootPhysicalSize.height, nameof(rootPhysicalSize));
            token = token.WithRootPhysicalSize(width, height);
        }
        using var submission = new DorotiSceneSubmission(scene, token, _activeFrameTransaction.Value);
        _capabilities
            .Require<ISceneHostCapability>(viewId, DorotiCapabilityIds.GraphicsScene, invocation)
            .Submit(viewId, submission, invocation);
    }

    public void render(Scene scene) =>
        SubmitScene(scene, DorotiUiInvocation.Managed("Doroti.Ui#DorotiView.render"));

    public void render(Scene scene, Size size)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(size);
        SubmitScene(scene, size, DorotiUiInvocation.Managed("Doroti.Ui#DorotiView.render"));
    }

    private static int ToPhysicalDimension(double value, string parameterName)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(parameterName);
        }

        return checked((int)Math.Round(value));
    }

    public Paragraph LayoutParagraph(ParagraphRequest request, DorotiUiInvocation invocation) =>
        _capabilities
            .Require<IParagraphHostCapability>(viewId, DorotiCapabilityIds.GraphicsText, invocation)
            .Layout(request, invocation);

    public ValueTask<Image> DecodeImageAsync(
        ReadOnlyMemory<byte> bytes,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    ) =>
        _capabilities
            .Require<IImageHostCapability>(viewId, DorotiCapabilityIds.GraphicsImage, invocation)
            .DecodeAsync(bytes, invocation, cancellationToken);

    public ValueTask<Image> DecodeSizedImageAsync(
        ReadOnlyMemory<byte> bytes,
        Func<long, long, TargetImageSize?> targetSize,
        bool allowUpscaling,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    ) =>
        _capabilities
            .Require<IImageHostCapability>(viewId, DorotiCapabilityIds.GraphicsImage, invocation)
            .DecodeSizedAsync(bytes, targetSize, allowUpscaling, invocation, cancellationToken);

    public void UpdateSemantics(SemanticsUpdate update, DorotiUiInvocation invocation) =>
        _capabilities
            .Require<ISemanticsHostCapability>(
                viewId,
                DorotiCapabilityIds.AccessibilitySemantics,
                invocation
            )
            .Update(update with { viewDevicePixelRatio = devicePixelRatio }, invocation);

    internal void SetSemanticsTreeEnabled(bool enabled, DorotiUiInvocation invocation) =>
        _capabilities
            .Require<ISemanticsHostCapability>(
                viewId,
                DorotiCapabilityIds.AccessibilitySemantics,
                invocation
            )
            .SetEnabled(enabled, invocation);

    public void updateSemantics(SemanticsUpdate update) =>
        UpdateSemantics(update, DorotiUiInvocation.Managed("Doroti.Ui#DorotiView.updateSemantics"));

    public void Dispose()
    {
        if (_disposed)
        {
            _capabilities.Dispose();
            return;
        }
        DorotiCleanup.Run(() => _callbackLifetime.Cancel(), () => _dispatcher.Remove(this), () => DisposeCore(closeHost: true));
    }

    internal void QuiesceCallbacks()
    {
        _capabilities.BeginClose();
        DorotiCleanup.Run(_callbackLifetime.Cancel, () => _dispatcher.Remove(this));
    }
    internal Task WaitForInvocationDrainAsync() => _capabilities.WaitForInvocationDrainAsync();

    internal void DisposeFromDispatcher() => DisposeCore(closeHost: true);

    private void DisposeCore(bool closeHost)
    {
        if (_disposed)
        {
            _capabilities.Dispose();
            return;
        }
        _disposed = true;
        Exception? cancellationFailure = null;
        try { _callbackLifetime.Cancel(); } catch (Exception error) { cancellationFailure = error; }
        _viewHost.MetricsChanged -= HandleMetricsChanged;
        _viewHost.LifecycleChanged -= HandleLifecycleChanged;
        _viewHost.CloseRequested -= HandleCloseRequested;
        _viewHost.Closed -= HandleClosed;
        if (_inputHost is not null)
        {
            _inputHost.PointerData -= HandlePointerData;
            _inputHost.KeyData -= HandleKeyData;
            _inputHost.FocusData -= HandleFocusData;
        }
        if (_environmentHost is not null)
        {
            _environmentHost.ConfigurationChanged -= HandlePlatformConfigurationChanged;
        }
        if (_semanticsHost is not null)
        {
            _semanticsHost.Action -= HandleSemanticsAction;
        }
        DorotiCleanup.Run(
            () => { if (cancellationFailure is not null) throw cancellationFailure; },
            () => { if (closeHost) _viewHost.Close(); },
            _capabilities.Dispose);
    }

    private void HandleMetricsChanged(ViewMetrics metrics)
    {
        if (_disposed || metrics.generation < _metrics.generation)
        {
            return;
        }

        metrics.Validate();
        var previous = _metrics;
        if (metrics.displayFeatures.SequenceEqual(previous.displayFeatures))
        {
            metrics = metrics.ReuseDisplayFeatures(previous);
        }

        Volatile.Write(ref _metrics, metrics);
        if (!previous.HasSameEnvironment(metrics))
        {
            _dispatcher.DispatchMetrics(this);
        }
    }

    private void HandleLifecycleChanged(AppLifecycleState state)
    {
        if (!_disposed)
        {
            _dispatcher.DispatchLifecycle(this, state);
        }
    }

    private void HandleCloseRequested()
    {
        if (!_disposed)
        {
            _dispatcher.DispatchLifecycle(this, AppLifecycleState.detached);
        }
    }

    private void HandleClosed()
    {
        _dispatcher.Remove(this);
        DisposeCore(closeHost: false);
    }

    private void HandlePointerData(PointerDataPacket packet) =>
        _dispatcher.DispatchPointer(
            this,
            _pointerContacts.Identify(packet, _dispatcher.NextPointerIdentifier)
        );

    private void HandleKeyData(KeyData data) => _dispatcher.DispatchKey(this, data);

    private void HandleFocusData(RawFocusData data) => _dispatcher.DispatchFocus(this, data);

    private void HandlePlatformConfigurationChanged(PlatformConfiguration configuration)
    {
        if (_disposed)
        {
            return;
        }

        var previous = _environmentConfiguration;
        _environmentConfiguration = configuration.Snapshot();
        if (previous?.HasSameValues(_environmentConfiguration) == true)
        {
            return;
        }

        _dispatcher.DispatchPlatformConfiguration(this, _environmentConfiguration, previous);
    }

    private void HandleSemanticsAction(SemanticsActionEvent action) =>
        _dispatcher.DispatchSemanticsAction(this, action);

    private sealed class SceneBuildScope(
        DorotiView owner,
        DorotiSceneBuildToken? previous,
        DorotiFrameTransaction? previousTransaction
    ) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner._activeBuildToken.Value = previous;
            owner._activeFrameTransaction.Value = previousTransaction;
        }
    }
}

public sealed class SemanticsBinding
{
    public static SemanticsBinding instance { get; } = new();

    public bool disableAnimations =>
        PlatformDispatcher.instance.accessibilityFeatures.disableAnimations;
}
