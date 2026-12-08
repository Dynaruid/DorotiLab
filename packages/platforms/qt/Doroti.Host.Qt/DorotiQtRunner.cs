using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Doroti.Hosting;
using Doroti.Skia.Rendering;
using Doroti.Skia.RuntimeEffects;
using Doroti.Ui;
using SkiaSharp;

namespace Doroti.Host.Qt;

/// <summary>
/// Runs the managed-owned Linux process against the versioned doroti.qt-host/v2 C ABI.
/// Native callbacks execute on Qt's GUI thread; host API calls are safe from any managed
/// thread because the native side queues all QObject access back to that thread.
/// </summary>
public static unsafe partial class DorotiQtRunner
{
    private const string NativeLibraryName = "doroti_qt_host";

    /// <summary>Prepare process requirements before invoking application constructors or Configure.</summary>
    public static int Run(Func<DorotiApplicationDescriptor> configureApplication, Action? prepareApplication = null)
    {
        ArgumentNullException.ThrowIfNull(configureApplication);
        PrepareProcess();
        prepareApplication?.Invoke();
        return Run(configureApplication(), null);
    }

    private static void PrepareProcess()
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Qt requires Linux.");
        QtRuntime.Configure();
        NativeFrameConfiguration.ValidateEnvironment();
        QtNativeV2.ValidateLayout();
        // Resolve the provider ABI now, before any application startup code.
        if (!NativeLibrary.TryLoad(NativeLibraryName, typeof(DorotiQtRunner).Assembly, null, out var library))
            throw new DllNotFoundException("The packaged Qt provider native runtime is unavailable.");
        try { NativeLibrary.GetExport(library, "doroti_qt_run_v2"); }
        finally { NativeLibrary.Free(library); }
        if (QtSkiaSurface.GraphiteEnabled)
            Skia.Vulkan.GraphiteNativeLibrary.Configure(Skia.Vulkan.GraphiteNativeLibrary.GetPackagedAsset());
    }

    private static int Run(DorotiApplicationDescriptor descriptor) => Run(descriptor, null);

    /// <summary>Preparation runs on the future Qt GUI thread before QApplication.
    /// Optional shims may register schemes here; keep their native modules loaded
    /// until Run returns. Do not create QObjects or another application/event loop.</summary>
    public static int Run(DorotiApplicationDescriptor descriptor, Action? prepareApplication)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException(
                "Doroti.Host.Qt can only launch on Linux. Build/publish graph validation may run on another host."
            );
        }

        QtRuntime.Configure();
        NativeFrameConfiguration.ValidateEnvironment();
        QtNativeV2.ValidateLayout();
        if (QtSkiaSurface.GraphiteEnabled)
        {
            Skia.Vulkan.GraphiteNativeLibrary.Configure(
                Skia.Vulkan.GraphiteNativeLibrary.GetPackagedAsset()
            );
        }

        using var platformViews = new QtPlatformViewHost();
        using var application = DorotiApplicationBoundary.Load(
            descriptor.ManifestAssembly,
            descriptor.ApplicationAssembly,
            descriptor.LaunchContext.RuntimeIdentifier,
            descriptor.NativePluginHandlers,
            platformViewFactories: platformViews.Factories
        );
        using var activation = descriptor.ViewConfiguration.Navigation?.ProtocolScheme is { } scheme
            ? new QtApplicationActivation(application.Manifest.ApplicationId, scheme, descriptor.LaunchContext.Arguments) : null;
        if (activation?.Redirected == true) return 0;
        QtDesktopWindowHost? desktop = null;
        Doroti.Desktop.DorotiWindowManager? windows = null;
        QtDesktopWindowFactory? factory = null;
        if (Doroti.Desktop.DesktopApplication.TryGetDefinition(descriptor, out var definition))
        {
            if (!QtSkiaSurface.GraphiteEnabled)
                throw new NotSupportedException("Qt Desktop requires Quick with Graphite/Vulkan.");
            desktop = new QtDesktopWindowHost();
            factory = new(descriptor, desktop, application);
            windows = new(factory, definition!.LifetimePolicy);
            windows.ExitRequested += QtDesktopWindowHost.Quit;
            windows.InitializationFailed += (_, error) =>
                Console.Error.WriteLine($"doroti.qt.desktop.failure={error}");
            windows.CreateMainWindowAsync(definition.MainWindow).GetAwaiter().GetResult();
        }
        using var sharedFramework = new DorotiSharedHostSession(descriptor, new QtApplicationDispatcher.Owner());
        var session = sharedFramework.Session;
        if (factory is not null) factory.SharedFramework = sharedFramework;
        using var state = new QtManagedState(
            session,
            application,
            descriptor.ViewConfiguration,
            platformViews,
            prepareApplication, sharedFramework, sharedFramework.AllocateViewId()
        );
        state.Desktop = desktop;
        state.Activation = activation;
        if (desktop is not null) desktop.Fatal = state.CaptureFatal;
        var stateHandle = GCHandle.Alloc(state);
        try
        {
            sharedFramework.Start();
            var titleBytes = Encoding.UTF8.GetBytes(descriptor.ViewConfiguration.title);
            var applicationIdBytes = Encoding.UTF8.GetBytes(application.Manifest.ApplicationId);
            fixed (byte* title = titleBytes)
            fixed (byte* applicationId = applicationIdBytes)
            {
                var appearance = descriptor.ViewConfiguration.ResolveAppearance();
                var backdrop = appearance.ResolveBackdrop(isMacOS: false);
                var backdropMode = backdrop.mode switch
                {
                    WindowBackdropMode.experimentalAcrylic => WindowBackdropMode.acrylic,
                    WindowBackdropMode.liquidGlass => backdrop.fallback
                    == WindowBackdropFallback.solid
                        ? WindowBackdropMode.solid
                        : WindowBackdropMode.transparent,
                    _ => backdrop.mode,
                };
                var configuration = new QtNativeV2.Configuration(
                    new QtNativeV2.Utf8(title, checked((ulong)titleBytes.Length)),
                    new QtNativeV2.Utf8(applicationId, checked((ulong)applicationIdBytes.Length)),
                    checked((int)descriptor.ViewConfiguration.logicalSize.width),
                    checked((int)descriptor.ViewConfiguration.logicalSize.height),
                    (uint)backdropMode,
                    (uint)backdrop.fallback,
                    (uint)appearance.titlebarStyle
                );
                var callbacks = new QtNativeV2.Callbacks(GCHandle.ToIntPtr(stateHandle));
                int exitCode;
                try
                {
                    exitCode = NativeMethods.Run(in configuration, in callbacks);
                }
                catch (DllNotFoundException error)
                {
                    throw new WebViewException(
                        WebViewError.Unsupported,
                        "Qt native runtime/shim is missing. Install system Qt dependencies and deploy the sibling Doroti shims. "
                            + error.Message
                    );
                }
                if (exitCode is >= 80 and <= 83)
                {
                    throw new WebViewException(
                        WebViewError.Unsupported,
                        "Qt WebEngine startup dependency is unavailable: "
                            + (
                                exitCode switch
                                {
                                    80 => "Qt >= 6.8 runtime",
                                    81 => "QtWebEngineProcess helper",
                                    82 => "WebEngine .pak resources",
                                    _ => "WebEngine locales (en-US.pak)",
                                }
                            )
                    );
                }

                if (exitCode is >= 64 and <= 70)
                {
                    return exitCode;
                }

                state.ThrowIfFatal();
                state.ValidateTerminalCoverage();
                if (ShouldWriteSummary())
                {
                    state.WriteDiagnostics();
                }

                return exitCode;
            }
        }
        finally
        {
            desktop?.Fail(new ObjectDisposedException("Qt native run has ended."));
            factory?.Dispose();
            GC.KeepAlive(windows);
            stateHandle.Free();
        }
    }

    private static bool ShouldWriteSummary()
    {
#if DEBUG
        return true;
#else
        return string.Equals(
            Environment.GetEnvironmentVariable("DOROTI_QT_DIAGNOSTICS"),
            "1",
            StringComparison.Ordinal
        );
#endif
    }

    internal sealed class QtManagedState : IDisposable
    {
        private readonly object _gate = new();
        private readonly HashSet<ulong> _terminalTokens = [];
        private readonly Dictionary<ulong, SkiaPaintCompletion?> _paintCompletions = [];
        private readonly Dictionary<string, string> _nativeDiagnostics = new(
            StringComparer.Ordinal
        );
        private long _frameMismatchCount;
        private string? _lastFrameMismatch;
        private long _replacementMetricsGeneration = -1;
        private long _replacementResizeGeneration = -1;
        private long _replacementSurfaceGeneration = -1;
        private readonly DorotiApplicationBoundary _application;
        private readonly DorotiSharedHostSession _sharedFramework;
        private readonly ulong _viewId;
        private readonly DorotiViewConfiguration _configuration;
        internal QtPlatformViewHost PlatformViews { get; }
        internal Action? PrepareApplication { get; }
        private PlatformViewCoordinator? _platformCoordinator;
        private Exception? _fatal;
        private QtNativeV2.HostApi _hostApi;
        private nint _viewHandle;
        private long _rasterized;
        private long _rasterizedSuperseded;
        private long _presented;
        private long _replayed;
        private long _superseded;
        private long _failed;
        internal ulong RendererContextIdentity { get; set; }
        private bool _disposed;
        private QtNativeServices? _services;

        private readonly GRGlGetProcedureAddressDelegate _glResolver;

        internal QtManagedState(
            DorotiHostSession session,
            DorotiApplicationBoundary application,
            DorotiViewConfiguration configuration,
            QtPlatformViewHost platformViews,
            Action? prepareApplication, DorotiSharedHostSession sharedFramework, ulong viewId
        )
        {
            _sharedFramework = sharedFramework;
            _viewId = viewId;
            PlatformViews = platformViews;
            PrepareApplication = prepareApplication;
            Session = session;
            _application = application;
            _configuration = configuration;
            _glResolver = ResolveGlProcedure;
            Surface = new(_glResolver);
        }

        internal DorotiHostSession Session { get; }
        internal QtSkiaSurface Surface { get; }
        internal QtHostAdapter? Host { get; private set; }
        internal SkiaSceneRenderer? Renderer { get; private set; }
        internal string Title => _configuration.title;
        internal QtTitlebarAppearance? TitlebarAppearance { get; private set; }
        internal QtDesktopWindowHost? Desktop { get; set; }
        internal DorotiView? View { get; private set; }
        internal QtApplicationActivation? Activation { get; set; }
        internal ulong CurrentFrameToken { get; set; }

        internal void SetHost(nint viewHandle, in QtNativeV2.HostApi hostApi, nint submitSemantics)
        {
            if (
                hostApi.AbiVersion != QtNativeV2.AbiVersion
                || hostApi.StructSize < (uint)sizeof(QtNativeV2.HostApi)
                || (hostApi.FeatureBits & QtNativeV2.RequiredFeatures)
                    != QtNativeV2.RequiredFeatures
                || hostApi.RequestFrame == null
                || hostApi.RequestClose == null
                || hostApi.GetGlProcAddress == null
                || hostApi.Resize == null
                || hostApi.SetClipboardText == null
                || hostApi.RequestClipboardText == null
                || hostApi.SetCursor == null
                || hostApi.SetTextClient == null
                || hostApi.UpdateTextState == null
                || hostApi.SetCaretRect == null
                || hostApi.ClearTextClient == null
                || hostApi.UpdateSemantics == null
                || hostApi.ClearSemantics == null
                || (QtSkiaSurface.GraphiteEnabled && hostApi.PreparePresent == null)
                || (hostApi.FeatureBits & QtQuickNative.Feature) != 0
                    && (hostApi.FeatureBits & (QtQuickNative.ConsumerCompletionFeature | QtQuickNative.FramePreparationFeature))
                        != (QtQuickNative.ConsumerCompletionFeature | QtQuickNative.FramePreparationFeature)
            )
            {
                throw new InvalidDataException(
                    "The native Qt host API does not satisfy doroti.qt-host/v2."
                );
            }
            lock (_gate)
            {
                _viewHandle = viewHandle;
                _hostApi = hostApi;
            }
            Surface.ConfigureQuick(
                viewHandle,
                (hostApi.FeatureBits & QtQuickNative.Feature) != 0,
                (hostApi.FeatureBits & QtQuickNative.NativeTexturesFeature) != 0
                    && Environment.GetEnvironmentVariable("DOROTI_LINUX_NATIVE_TEXTURES") == "1"
            );
            if (Desktop is not null)
            {
                if (!Surface.QuickEnabled)
                    throw new NotSupportedException("Qt Desktop requires a Quick-enabled native shim.");
                Desktop.Attach(viewHandle);
            }
            var host = new QtHostAdapter(
                viewHandle,
                hostApi,
                checked((int)_configuration.logicalSize.width),
                checked((int)_configuration.logicalSize.height), _viewId, submitSemantics
            );
            var renderer = new SkiaSceneRenderer(
                _viewId,
                host,
                _configuration.backgroundColor,
                _configuration.darkBackgroundColor,
                QtSkiaSurface.GraphiteEnabled
                    ? "linux-x64/qt6-vulkan/graphite"
                    : "linux-x64/qt6-opengl/skia-gl",
                QtSkiaSurface.GraphiteEnabled
                    ? DorotiSkiaRuntimeEffects.NativeGraphiteVulkanBackend
                    : DorotiSkiaRuntimeEffects.QtGpuBackend,
                Surface.QuickEnabled ? "Qt/Quick/Graphite-Vulkan"
                    : QtSkiaSurface.GraphiteEnabled ? "Qt/QWindow/Graphite-Vulkan"
                    : DorotiSkiaRuntimeEffects.QtGpuBackend,
                enablePictureRasterCache: !QtSkiaSurface.GraphiteEnabled
            );
            Doroti.Skia.Fonts.NativeDefaultFonts.Register(renderer);
            renderer.SemanticsFeatures = new(true, true,
                [SemanticsRole.dialog, SemanticsRole.alertDialog, SemanticsRole.table, SemanticsRole.row, SemanticsRole.cell,
                 SemanticsRole.columnHeader, SemanticsRole.list, SemanticsRole.listItem, SemanticsRole.tab, SemanticsRole.tabBar,
                 SemanticsRole.menu, SemanticsRole.menuItem, SemanticsRole.menuItemCheckbox, SemanticsRole.menuItemRadio,
                 SemanticsRole.progressBar, SemanticsRole.form, SemanticsRole.tooltip, SemanticsRole.status, SemanticsRole.alert],
                [SemanticsAction.tap, SemanticsAction.setText, SemanticsAction.setSelection, SemanticsAction.expand,
                 SemanticsAction.collapse, SemanticsAction.showOnScreen, SemanticsAction.scrollToTextRange],
                "QAccessible text coordinates require current layout runs; password text geometry is suppressed.");
            if (QtSkiaSurface.GraphiteEnabled && Surface.NativeTexturesConfigured)
                renderer.EnableNativeTextures(NativeTexturePlatform.Linux);
            Surface.GpuResourcesReleasing += renderer.InvalidateGpuContextResources;
            var messages = new QtPlatformMessageCapability();
            _services = new(viewHandle, action => View?.DispatchPlatformEvent(action));
            TitlebarAppearance = new QtTitlebarAppearance(host.RequestInvalidate);
            var capabilities = new DorotiViewCapabilities(
                QtSkiaSurface.GraphiteEnabled
                    ? "linux-x64/qt6-vulkan/graphite"
                    : "linux-x64/qt6-opengl/skia-gl", _sharedFramework.Capabilities
            )
                { HostDisplayName = "Linux Qt" }
                .Register<IViewHostCapability>(DorotiCapabilityIds.WindowLifecycle, host)
                .Register<IWindowTitlebarHostCapability>(
                    DorotiCapabilityIds.WindowTitlebar,
                    TitlebarAppearance
                )
                .Register<IViewHostCapability>(DorotiCapabilityIds.ViewLifecycleMetrics, host)
                .Register<IFrameHostCapability>(DorotiCapabilityIds.ViewFrameDispatch, host)
                .Register<IInputHostCapability>(DorotiCapabilityIds.InputEvents, host)
                .Register<ITextInputHostCapability>(DorotiCapabilityIds.TextInput, host)
                .Register<IPlatformServicesHostCapability>(
                    DorotiCapabilityIds.PlatformServices,
                    host
                )
                .Register<IFilePickerHostCapability>(DorotiCapabilityIds.FilePicker, _services)
                .Register<IOsDragDropHostCapability>(DorotiCapabilityIds.OsDragDrop, _services.Drop)
                .Register<IOsDragSourceHostCapability>(DorotiCapabilityIds.OsDragSource, _services)
                .Register<IUrlLauncherHostCapability>(DorotiCapabilityIds.UrlLauncher, host)
                .Register<IPlatformFeedbackHostCapability>(DorotiCapabilityIds.PlatformFeedback, new QtFeedback())
                .Register<IPlatformEnvironmentHostCapability>(
                    DorotiCapabilityIds.PlatformEnvironment,
                    host
                )
                .Register<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene, renderer)
                .Register<IParagraphHostCapability>(DorotiCapabilityIds.GraphicsText, renderer)
                .Register<IFontHostCapability>(DorotiCapabilityIds.GraphicsFont, renderer)
                .Register<ITextureHostCapability>(DorotiCapabilityIds.GraphicsTexture, renderer)
                .Register<IImageHostCapability>(DorotiCapabilityIds.GraphicsImage, renderer)
            .Register<ISceneRasterizationHostCapability>(DorotiCapabilityIds.GraphicsSceneSnapshot, renderer)
                .Register<ISemanticsHostCapability>(
                    DorotiCapabilityIds.AccessibilitySemantics,
                    renderer
                );
            _sharedFramework.RegisterManagedPlugins(capabilities);
            _sharedFramework.OwnService(_application.ApplicationResources);
            if (Desktop?.WindowContext is { } context)
            {
                _sharedFramework.OwnService(context.Windows);
                capabilities.Register<IWindowService>(DorotiCapabilityIds.WindowService, context.Windows, DorotiCapabilityOwnership.Borrowed);
                capabilities.Register<IWindowingHostCapability>(DorotiCapabilityIds.Windowing, context.Windows, DorotiCapabilityOwnership.Borrowed);
            }
            if (_application.Manifest.PlatformViews.Length != 0)
            {
                PlatformViews.Bind(
                    viewHandle,
                    host.ClearClient,
                    CaptureFatal,
                    action => View?.DispatchPlatformEvent(action)
                );
                PlatformViews.QuickSurface = Surface.QuickEnabled ? Surface : null;
                PlatformViews.Resources = _application.ApplicationResources;
                PlatformViews.ApplicationId = _application.Manifest.ApplicationId;
                _platformCoordinator = _application.ConfigurePlatformViews(
                    capabilities,
                    _viewId,
                    PlatformViews
                );
                PlatformViews.Configure(_platformCoordinator);
                var channel = new Framework.Services.PlatformViewChannelAdapter(
                    _platformCoordinator,
                    messages
                );
                _application.Configure(capabilities, channel, DorotiCapabilityOwnership.Borrowed);
                renderer.PlatformScenePainter = (canvas, commands, descriptor, width, height) =>
                    PlatformViews.Draw(renderer, canvas, commands, descriptor, width, height);
            }
            else
            {
                _application.Configure(capabilities, messages, DorotiCapabilityOwnership.Borrowed);
            }

            ApplicationNavigationHost? navigation = null;
            if (_configuration.Navigation is { } navigationOptions)
            {
                var store = navigationOptions.RestorationId is { } restorationId
                    ? new FileRestorationStore(QtApplicationStorage.NavigationDirectory(_application.Manifest.ApplicationId), restorationId) : null;
                navigation = new(Activation?.InitialLocation, store?.Read(), store is null ? null : store.Write,
                    initialSource: Activation?.InitialLocation is null ? ApplicationActivationSource.Launch : ApplicationActivationSource.Protocol);
                capabilities.Register<IApplicationNavigationHostCapability>(DorotiCapabilityIds.ApplicationNavigation, navigation);
                Session.dispatcher.defaultRouteName = navigation.Current.Location;
                host.LifecycleChanged += _ => navigation.Checkpoint();
            }
            DorotiView? view = null;
            try
            {
                using var dispatcherScope = Session.dispatcher.EnterScope();
                view = Session.dispatcher.RegisterView(_viewId, capabilities);
                renderer.AttachFrameworkTrace(view.FrameTrace);
                if (Desktop?.WindowContext is { } windowContext) windowContext.Windows.AttachView(windowContext.Window.Id, view);
                Session.AttachView(view);
                Host = host;
                Renderer = renderer;
                View = view;
                if (navigation is not null)
                    Activation?.Attach(value => view.DispatchPlatformEvent(() =>
                    { if (!_disposed) navigation.Activate(value); }));
                renderer.AttachSurface(host.RequestInvalidate);
                host.Show();
                view.ScheduleFrame(DorotiUiInvocation.Managed("Qt host initial scene"));
            }
            catch
            {
                if (view is null)
                {
                    capabilities.Dispose();
                }
                else
                {
                    view.Dispose();
                }

                throw;
            }
        }

        private nint ResolveGlProcedure(string name)
        {
            var length = Encoding.UTF8.GetByteCount(name);
            Span<byte> bytes = length <= 512 ? stackalloc byte[length] : new byte[length];
            Encoding.UTF8.GetBytes(name.AsSpan(), bytes);
            fixed (byte* data = bytes)
            {
                QtNativeV2.HostApi hostApi;
                nint viewHandle;
                lock (_gate)
                {
                    hostApi = _hostApi;
                    viewHandle = _viewHandle;
                }
                return hostApi.GetGlProcAddress(
                    viewHandle,
                    new QtNativeV2.Utf8(data, checked((ulong)bytes.Length))
                );
            }
        }

        internal void RecordRasterized(ulong token, SkiaPaintCompletion? completion)
        {
            lock (_gate)
            {
                _paintCompletions[token] = completion;
            }

            Interlocked.Increment(ref _rasterized);
        }

        internal void PreparePresent() => _hostApi.PreparePresent(_viewHandle);

        internal void RecordTerminal(ulong token, QtNativeV2.TerminalState terminal)
        {
            if (_quickCompositionToken == token)
            {
                _quickCompositionToken = 0;
                PlatformViews.FinishFrame(
                    terminal
                        is QtNativeV2.TerminalState.Presented
                            or QtNativeV2.TerminalState.Replayed
                );
            }
            lock (_gate)
            {
                if (!_terminalTokens.Add(token))
                {
                    throw new InvalidDataException(
                        $"Qt frame token {token} received more than one terminal ACK."
                    );
                }

                var hadRaster = _paintCompletions.Remove(token, out var completion);
                if (hadRaster && terminal == QtNativeV2.TerminalState.Superseded)
                {
                    _rasterizedSuperseded++;
                    if (completion is { } cancelled)
                    {
                        Renderer?.SupersedePaint(
                            cancelled,
                            "Qt replaced or closed an unpresented GPU frame."
                        );
                    }
                }
                else if (hadRaster && completion is { } painted)
                {
                    if (terminal == QtNativeV2.TerminalState.Failed)
                    {
                        Renderer?.FailPaint(painted, "Qt presentation failed.");
                    }
                    else
                    {
                        Renderer?.CompletePaint(painted);
                        terminal = painted.IsNewFrame
                            ? QtNativeV2.TerminalState.Presented
                            : QtNativeV2.TerminalState.Replayed;
                    }
                }
                switch (terminal)
                {
                    case QtNativeV2.TerminalState.Presented:
                        _presented++;
                        Desktop?.FramePresented();
                        break;
                    case QtNativeV2.TerminalState.Replayed:
                        _replayed++;
                        Desktop?.FramePresented();
                        break;
                    case QtNativeV2.TerminalState.Superseded:
                        _superseded++;
                        break;
                    case QtNativeV2.TerminalState.Failed:
                        _failed++;
                        break;
                    default:
                        throw new InvalidDataException(
                            $"Unknown Qt terminal frame state {(uint)terminal}."
                        );
                }
            }
        }

        private ulong _quickCompositionToken;
        internal ulong PreparedFrameToken;
        internal long PreparedPulses;

        internal void AwaitQuickCompositionTerminal(ulong token)
        {
            if (_quickCompositionToken != 0)
            {
                throw new InvalidOperationException(
                    "Qt Quick composition is awaiting frameSwapped."
                );
            }

            _quickCompositionToken = token;
        }

        internal void CaptureFatal(Exception exception)
        {
            PlatformViews.CancelPending();
            ArgumentNullException.ThrowIfNull(exception);
            lock (_gate)
            {
                _fatal ??= exception;
            }

            Console.Error.WriteLine($"doroti.qt managed.fatal={exception}");
            Console.Error.WriteLine($"doroti.qt managed.failureContext={JsonSerializer.Serialize(new
            {
                frameToken = CurrentFrameToken,
                resizeGeneration = Host?.ResizeTarget.Generation,
                surfaceGeneration = Host?.Metrics.surfaceGeneration,
                physicalWidth = Host?.Metrics.physicalSize.width,
                physicalHeight = Host?.Metrics.physicalSize.height,
                dpr = Host?.Metrics.devicePixelRatio,
            })}");
            RequestClose();
        }

        internal void RecordDiagnostic(string key, string value)
        {
            if (key == "qpa")
            {
                Surface.SetQpaPlatform(value);
            }

            lock (_gate)
            {
                _nativeDiagnostics[key] = value;
            }

            if (key != "semantics.nodes")
            {
                Console.Error.WriteLine($"doroti.qt {key}={value}");
            }
        }

        internal void RecordFrameMismatch(DorotiFrameMatchResult? match)
        {
            if (match is null) return;
            _frameMismatchCount++;
            _lastFrameMismatch = $"{match.MismatchCode}: {match.Detail}";
            if (Host is null || View is null) return;
            var epoch = Host.ViewEpoch;
            if (_replacementMetricsGeneration == epoch.MetricsGeneration
                && _replacementResizeGeneration == epoch.ResizeTargetGeneration
                && _replacementSurfaceGeneration == Host.SurfaceGeneration)
                return;
            _replacementMetricsGeneration = epoch.MetricsGeneration;
            _replacementResizeGeneration = epoch.ResizeTargetGeneration;
            _replacementSurfaceGeneration = Host.SurfaceGeneration;
            View.ScheduleFrame(DorotiUiInvocation.Managed("Qt stale scene replacement"));
        }

        internal void WriteDiagnostics()
        {
            object snapshot;
            lock (_gate)
            {
                var renderer = Renderer?.Diagnostics;
                snapshot = new
                {
                    schemaVersion = "doroti.linux-qt-diagnostics/v1",
                    native = _nativeDiagnostics,
                    metrics = Host is null
                        ? null
                        : new
                        {
                            width = Host.Metrics.physicalSize.width,
                            height = Host.Metrics.physicalSize.height,
                            dpr = Host.Metrics.devicePixelRatio,
                            Host.Metrics.generation,
                            Host.Metrics.surfaceGeneration,
                            lifecycle = Host.Metrics.lifecycleState.ToString(),
                        },
                    frames = new
                    {
                        rasterized = _rasterized,
                        presented = _presented,
                        replayed = _replayed,
                        rasterizedSuperseded = _rasterizedSuperseded,
                        superseded = _superseded,
                        failed = _failed,
                        rendererSubmitted = renderer?.Submitted,
                        rendererPending = renderer?.PendingScene,
                        mismatchCount = _frameMismatchCount,
                        lastMismatch = _lastFrameMismatch,
                    },
                    inputCount = Host?.InputSequence ?? 0,
                    compositionFrames = PlatformViews.CommittedFrames,
                    quickPeakReservedBytes = Surface.QuickPeakReservedBytes,
                    quickReservedBytes = Surface.QuickGpu?.ReservedBytes ?? 0,
                    quickTextureBudgetBytes = Surface.QuickGpu?.TextureBudgetBytes ?? Surface.QuickTextureBudgetBytes,
                    quickPeakTextureBudgetBytes = Math.Max(Surface.QuickPeakTextureBudgetBytes,
                        Surface.QuickGpu?.PeakTextureBudgetBytes ?? 0),
                    quickTextureBudgets = Surface.QuickTextureBudgets ?? Surface.QuickGpu?.TextureBudgets,
                    quickRetiringLayers = Surface.QuickGpu?.RetiringLayers ?? 0,
                    quickPeakRetiringLayers = Math.Max(Surface.QuickPeakRetiringLayers,
                        Surface.QuickGpu?.PeakRetiringLayers ?? 0),
                    quickTimings = Surface.QuickTimings ?? Surface.QuickGpu?.Timings,
                    quickNativeCommitTimings = Surface.QuickNativeCommitTimings,
                    semanticsNodes = _nativeDiagnostics.GetValueOrDefault("semantics.nodes", "0"),
                    renderer = renderer?.Backend,
                    softwareFallback = false,
                    softwareVulkan = Surface.SoftwareVulkan,
                    fullFrameCpuCopies = 0,
                    nativeFrameMode = NativeFrameConfiguration.Mode,
                    frameworkPreparedPulses = PreparedPulses,
                    quickMaximumPending = Surface.QuickGpu?.MaximumFramesInFlight ?? Surface.QuickMaximumFrames,
                    quickConsumersSubmitted = Surface.QuickGpu?.ConsumerSubmissions ?? Surface.QuickConsumerSubmissions,
                    quickConsumersCompleted = Surface.QuickGpu?.CompletedConsumers ?? Surface.QuickCompletedConsumers,
                    gpuRetirement = Surface.QuickEnabled ? "producer-copy-fence-and-Qt-afterFrameEnd-consumer-fence"
                    : QtSkiaSurface.GraphiteEnabled ? "owner-thread-poll"
                    : "OpenGL",
                };
            }
            Console.Error.WriteLine($"doroti.qt.summary={JsonSerializer.Serialize(snapshot)}");
        }

        internal void NativeClosed()
        {
            lock (_gate)
            {
                _viewHandle = 0;
            }

            _services?.Dispose();
            PlatformViews.NativeClosed();
        }

        internal void RequestClose()
        {
            if (Desktop is not null)
            {
                Desktop.Abort();
                return;
            }
            QtNativeV2.HostApi hostApi;
            nint viewHandle;
            lock (_gate)
            {
                hostApi = _hostApi;
                viewHandle = _viewHandle;
            }
            if (viewHandle != 0 && hostApi.RequestClose != null)
            {
                hostApi.RequestClose(viewHandle);
            }
        }

        internal void ThrowIfFatal()
        {
            Exception? fatal;
            lock (_gate)
            {
                fatal = _fatal;
            }

            if (fatal is not null)
            {
                throw new InvalidOperationException(
                    "The Qt managed callback entered a fatal state.",
                    fatal
                );
            }
        }

        internal void ValidateTerminalCoverage()
        {
            lock (_gate)
            {
                if (_failed != 0)
                {
                    throw new InvalidOperationException(
                        $"Qt reported {_failed} failed frame terminal ACKs."
                    );
                }

                if (
                    _paintCompletions.Count != 0
                    || _rasterized != _presented + _replayed + _rasterizedSuperseded
                )
                {
                    throw new InvalidOperationException(
                        $"Qt frame ACK mismatch: rasterized={_rasterized}, presented={_presented}, replayed={_replayed}, superseded={_superseded}."
                    );
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Activation?.Detach();
            _services?.Dispose();
            if (View is { } view)
            {
                Session.DetachView(view);
                view.Dispose();
                View = null;
            }
            PlatformViews.CancelPending();
            _platformCoordinator?.DisposalCompletion.GetAwaiter().GetResult();
            Surface.Dispose();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnPrepareApplication(nint context) =>
        Guard(context, state => state.PrepareApplication?.Invoke());

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnViewCreated(nint context, nint viewHandle, QtNativeV2.HostApi* hostApi) =>
        Guard(
            context,
            state =>
            {
                if (hostApi == null)
                {
                    throw new InvalidDataException("Qt supplied a null host API table.");
                }

                var submitSemantics = hostApi->StructSize >= sizeof(QtNativeV2.HostApiWithSemantics)
                    && (hostApi->FeatureBits & QtNativeV2.HostApiWithSemantics.Feature) != 0
                    ? ((QtNativeV2.HostApiWithSemantics*)hostApi)->SubmitSemantics : 0;
                state.SetHost(viewHandle, in *hostApi, submitSemantics);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnRender(
        nint context,
        nint viewHandle,
        QtNativeV2.Surface* surface,
        ulong frameToken
    )
    {
        var presented = false;
        var attemptedPaint = false;
        SkiaPaintDisposition disposition = default;
        var result = Guard(
            context,
            state =>
            {
                _ = viewHandle;
                state.CurrentFrameToken = frameToken;
                if (surface == null)
                {
                    throw new InvalidDataException("Qt supplied a null surface descriptor.");
                }

                if (state.Host is null || state.Renderer is null)
                {
                    throw new InvalidOperationException(
                        "Qt render arrived before the Doroti view was attached."
                    );
                }

                if (state.RendererContextIdentity == 0)
                {
                    state.RendererContextIdentity = surface->ContextIdentity;
                }
                else if (state.RendererContextIdentity != surface->ContextIdentity)
                {
                    state.Renderer.AttachSurface(state.Host.RequestInvalidate);
                    state.RendererContextIdentity = surface->ContextIdentity;
                }
                var prepared = state.PreparedFrameToken == frameToken;
                state.PreparedFrameToken = 0;
                state.Host.BeginFrame(in *surface, prepareFramework: !prepared);
                state.Surface.PollGpuWork();
                var admission = NativeFrameAdmissionPolicy.Decide(
                    state.Renderer.ShaderSceneAdmission, state.Surface.PendingGpuFrames,
                    state.PlatformViews.HasComposition, state.Surface.HasSerialGpuFrames,
                    state.Surface.ViewportChanged(in *surface), supportsTwoFrames: QtSkiaSurface.GraphiteEnabled);
                state.Surface.FrameAdmission = admission;
                if (!admission.Admitted) return;
                if (!state.PlatformViews.TryBeginFrame())
                {
                    return;
                }

                SkiaPaintResult paint = default;
                presented = state.Surface.Render(
                    in *surface,
                    (skiaSurface, width, height) =>
                    {
                        attemptedPaint = true;
                        paint = admission.FreshOnly ? state.Renderer.PaintNewShaderScene(
                            skiaSurface, width, height, state.Host.ResizeTarget) : state.Renderer.Paint(
                            skiaSurface,
                            width,
                            height,
                            state.Host.ResizeTarget
                        );
                        disposition = paint.Disposition;
                        var caption =
                            state.Surface.QuickEnabled && surface->TitlebarHeight != 0
                                ? state.Surface.QuickCaptionCanvas(in *surface)
                                : skiaSurface.Canvas;
                        QtTitlebarPainter.Paint(
                            caption,
                            state.Title,
                            in *surface,
                            state.TitlebarAppearance?.Theme
                        );
                    },
                    shouldPresent: () => paint.ShouldPresent,
                    beforePresent: state.PreparePresent,
                    frameToken: frameToken
                );
                if (paint.Disposition == SkiaPaintDisposition.superseded)
                    state.RecordFrameMismatch(paint.MatchResult);
                if (presented && state.Surface.QuickEnabled)
                {
                    state.AwaitQuickCompositionTerminal(frameToken);
                }
                else
                {
                    state.PlatformViews.FinishFrame(presented);
                }

                var completion = paint.Completion;
                if (presented)
                {
                    state.RecordRasterized(frameToken, completion);
                }
                else if (completion is { } pending)
                {
                    state.Renderer.FailPaint(
                        pending,
                        "Vulkan swapchain became out of date before presentation."
                    );
                }
            }
        );
        if (result == 0 && !presented)
            return attemptedPaint && disposition == SkiaPaintDisposition.empty
                && GetState(context).Surface.QuickEnabled
                && GetState(context).Host?.SupportsIdleFrameElision == true ? 2 : 1;
        return result;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnPollGpuWork(nint context, nint viewHandle)
    {
        var complete = false;
        var result = Guard(context, state => complete = state.Surface.PollGpuWork());
        return result == 0 && !complete ? 1 : result;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnQtConsumerSubmitted(nint context, nint viewHandle) =>
        Guard(context, state => state.Surface.QuickGpu?.QtConsumerSubmitted());

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int OnPrepareFrame(nint context, nint viewHandle, QtNativeV2.Surface* surface, ulong token) =>
        Guard(context, state =>
        {
            if (surface == null || surface->AbiVersion != QtNativeV2.AbiVersion || surface->StructSize < sizeof(QtNativeV2.Surface))
                throw new InvalidDataException("Qt framework preparation descriptor is invalid.");
            state.PreparedFrameToken = token;
            state.PreparedPulses++;
            state.Host?.BeginFrame(in *surface);
        });

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnFrameTerminal(
        nint context,
        nint viewHandle,
        ulong frameToken,
        uint terminalState,
        ulong surfaceGeneration,
        long timestampMicroseconds
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = (viewHandle, surfaceGeneration, timestampMicroseconds);
                state.RecordTerminal(frameToken, (QtNativeV2.TerminalState)terminalState);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnSurfaceDestroying(
        nint context,
        nint viewHandle,
        ulong surfaceGeneration,
        ulong contextIdentity
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                state.Surface.Release(surfaceGeneration, contextIdentity);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnDiagnostic(nint context, QtNativeV2.Utf8 key, QtNativeV2.Utf8 value) =>
        GuardVoid(context, state => state.RecordDiagnostic(Decode(key), Decode(value)));

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnFatal(nint context, int errorCode, QtNativeV2.Utf8 message) =>
        GuardVoid(
            context,
            state =>
                state.CaptureFatal(
                    new InvalidOperationException($"Qt native fatal {errorCode}: {Decode(message)}")
                )
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnMetricsChanged(
        nint context,
        nint viewHandle,
        QtNativeV2.Metrics* metrics
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                if (
                    metrics == null
                    || metrics->AbiVersion != QtNativeV2.AbiVersion
                    || metrics->StructSize < sizeof(QtNativeV2.Metrics)
                )
                {
                    throw new InvalidDataException("Qt supplied an invalid metrics descriptor.");
                }

                state.Host?.ApplyMetrics(in *metrics);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnLifecycleChanged(
        nint context,
        nint viewHandle,
        uint lifecycle,
        long timestamp
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = (viewHandle, timestamp);
                state.Host?.ApplyLifecycle(lifecycle);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnCloseRequested(nint context, nint viewHandle) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                if (state.Desktop is not null) state.Desktop.RequestClose();
                else state.Host?.RaiseCloseRequested();
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnClosed(nint context, nint viewHandle) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                // The generic Closed handler disposes DorotiView immediately.
                // Unmount the framework branch while its invocation scope and
                // capabilities are still alive, before forwarding that event.
                if (state.Desktop is null && state.View is { } view)
                    state.Session.DetachView(view);
                state.NativeClosed();
                if (state.Desktop is not null)
                {
                    state.Dispose();
                }
                else state.Host?.RaiseClosed();
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnPointer(nint context, nint viewHandle, QtNativeV2.Pointer* pointer) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                if (
                    pointer == null
                    || pointer->AbiVersion != QtNativeV2.AbiVersion
                    || pointer->StructSize < 120
                )
                {
                    return; // Legacy ABI prefix; pan-zoom tail is optional.
                }

                state.Host?.ApplyPointer(in *pointer);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnKey(nint context, nint viewHandle, QtNativeV2.Key* key) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                if (
                    key == null
                    || key->AbiVersion != QtNativeV2.AbiVersion
                    || key->StructSize < sizeof(QtNativeV2.Key)
                )
                {
                    return;
                }

                state.Host?.ApplyKey(in *key, Decode(key->Character));
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnFocus(nint context, nint viewHandle, uint focused, long timestamp) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                state.Host?.ApplyFocus(focused != 0, timestamp);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnTextEditing(
        nint context,
        nint viewHandle,
        QtNativeV2.TextState* editing
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                if (
                    editing == null
                    || editing->AbiVersion != QtNativeV2.AbiVersion
                    || editing->StructSize < sizeof(QtNativeV2.TextState)
                )
                {
                    return;
                }

                state.Host?.ApplyTextEditing(
                    Decode(editing->Text),
                    editing->SelectionBase,
                    editing->SelectionExtent,
                    editing->ComposingBase,
                    editing->ComposingExtent
                );
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnTextAction(nint context, nint viewHandle, uint action) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                state.Host?.ApplyTextAction(action);
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnClipboardText(
        nint context,
        nint viewHandle,
        ulong requestId,
        QtNativeV2.Utf8 text
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                state.Host?.CompleteClipboard(requestId, Decode(text));
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnConfigurationChanged(
        nint context,
        nint viewHandle,
        QtNativeV2.Utf8 languages,
        uint brightness,
        uint alwaysUse24HourFormat,
        uint highContrast
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                state.Host?.ApplyConfiguration(
                    Decode(languages),
                    brightness,
                    alwaysUse24HourFormat != 0,
                    highContrast != 0
                );
            }
        );

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static void OnSemanticsAction(
        nint context,
        nint viewHandle,
        long nodeId,
        long action,
        QtNativeV2.Utf8 argumentsJson
    ) =>
        GuardVoid(
            context,
            state =>
            {
                _ = viewHandle;
                state.Host?.ApplySemanticsAction(nodeId, action, Decode(argumentsJson));
            }
        );

    private static int Guard(nint context, Action<QtManagedState> callback)
    {
        try
        {
            var state = GetState(context);
            using var scope = state.Session.state != DorotiHostSessionState.shutDown ? state.Session.dispatcher.EnterScope() : null;
            callback(state);
            return (int)QtNativeV2.Result.Ok;
        }
        catch (Exception exception)
        {
            TryCaptureFatal(context, exception);
            return (int)QtNativeV2.Result.ManagedFatal;
        }
    }

    private static void GuardVoid(nint context, Action<QtManagedState> callback)
    {
        try
        {
            var state = GetState(context);
            using var scope = state.Session.state != DorotiHostSessionState.shutDown ? state.Session.dispatcher.EnterScope() : null;
            callback(state);
        }
        catch (Exception exception)
        {
            TryCaptureFatal(context, exception);
        }
    }

    private static void TryCaptureFatal(nint context, Exception exception)
    {
        try
        {
            GetState(context).CaptureFatal(exception);
        }
        catch
        { /* Never allow a managed exception to cross the C ABI boundary. */
        }
    }

    private static QtManagedState GetState(nint context) =>
        (QtManagedState)(
            GCHandle.FromIntPtr(context).Target
            ?? throw new InvalidOperationException(
                "The Qt managed callback context is no longer available."
            )
        );

    private static string Decode(QtNativeV2.Utf8 value)
    {
        if (value.Data == null || value.Length == 0)
        {
            return string.Empty;
        }

        if (value.Length > int.MaxValue)
        {
            throw new InvalidDataException("Qt UTF-8 payload exceeds the managed size limit.");
        }

        return Encoding.UTF8.GetString(
            new ReadOnlySpan<byte>(value.Data, checked((int)value.Length))
        );
    }

    private static partial class NativeMethods
    {
        [LibraryImport(NativeLibraryName, EntryPoint = "doroti_qt_run_v2")]
        internal static partial int Run(
            in QtNativeV2.Configuration configuration,
            in QtNativeV2.Callbacks callbacks
        );
    }
}
