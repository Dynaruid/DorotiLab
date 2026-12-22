// <doroti-reviewed-framework-source />
// Flutter 56b8e1a8: packages/flutter/lib/src/services/binding.dart
using Doroti.Runtime;
using Doroti.Ui;

namespace Doroti.Framework.Services;

public abstract class ServicesBinding : SchedulerBinding
{
    private static readonly Doroti.Ui.DispatcherLocal<ServicesBinding?> _contextLocal_instance = new(() => default);
    internal static ServicesBinding? _instance { get => _contextLocal_instance.Value; set => _contextLocal_instance.Value = value; }
    internal virtual HardwareKeyboard _keyboard { get; private set; } = default!;
    internal virtual KeyEventManager _keyEventManager { get; private set; } = default!;
    internal virtual BinaryMessenger _defaultBinaryMessenger { get; private set; } = default!;
    public virtual ValueNotifier<long?> accessibilityFocus { get; private set; } =
        new ValueNotifier<long?>(null);
    internal virtual RestorationManager _restorationManager { get; set; } = default!;
    internal virtual Func<bool, Future>? _systemUiChangeCallback { get; set; } = default;
    internal virtual SystemContextMenuClient? _systemContextMenuClient { get; set; } = default;

    protected ServicesBinding(PlatformDispatcher? platformDispatcher = null)
        : base(platformDispatcher) { }

    protected override void initInstances()
    {
        base.initInstances();
        _instance = this;
        _defaultBinaryMessenger = createBinaryMessenger();
        _restorationManager = createRestorationManager();
        _initKeyboard();
        initLicenses();
        SystemChannels.system.setMessageHandler((message) => handleSystemMessage(message!));
        SystemChannels.accessibility.setMessageHandler(
            (message) => _handleAccessibilityMessage(message!)
        );
        SystemChannels.lifecycle.setMessageHandler(_handleLifecycleMessage);
        platformDispatcher.onAppLifecycleStateChanged = (_, state) =>
            DartRuntimePrimitives.Ignore(_handleLifecycleMessage($"AppLifecycleState.{state}"));
        SystemChannels.platform.setMethodCallHandler(_handlePlatformMessage);
        platformDispatcher.onViewFocusChange = handleViewFocusChanged;
        TextInput.ensureInitialized();
        readInitialLifecycleStateFromNativeWindow();
        _ = initializationComplete();
    }

    public static new ServicesBinding instance => checkInstance(_instance);

    public override void Dispose()
    {
        _restorationManager.flushData();
        _restorationManager.dispose();
        platformDispatcher.onKeyData = null;
        platformDispatcher.onViewFocusChange = null;
        platformDispatcher.onAppLifecycleStateChanged = null;
        if (ReferenceEquals(_instance, this)) _instance = null;
        base.Dispose();
    }
    public virtual HardwareKeyboard keyboard => _keyboard;
    public virtual KeyEventManager keyEventManager => _keyEventManager;

    internal virtual void _initKeyboard()
    {
        _keyboard = new HardwareKeyboard();
        _keyEventManager = new KeyEventManager(_keyboard, RawKeyboard.instance);
        _ = _keyboard
            .syncKeyboardState()
            .then(
                (_) =>
                {
                    platformDispatcher.onKeyData = _keyEventManager.handleKeyData;
                    // No Doroti host sends on this channel; see RawKeyboard for what
                    // that means. A message that did arrive before the first KeyData
                    // would switch KeyEventManager to raw events for good, and it
                    // would then drop every KeyData.
                    SystemChannels.keyEvent.setMessageHandler(_keyEventManager.handleRawKeyMessage);
                }
            );
    }

    public virtual BinaryMessenger defaultBinaryMessenger => _defaultBinaryMessenger;
    public static RootIsolateToken? rootIsolateToken => DorotiUiLibrary.RootIsolateToken.instance;
    public virtual ChannelBuffers channelBuffers => DorotiUiLibrary.channelBuffers;

    public virtual BinaryMessenger createBinaryMessenger()
    {
        return new _DefaultBinaryMessenger();
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual void handleMemoryPressure()
    {
        Asset_bundleLibrary.rootBundle.clear();
    }

    public virtual async Future handleSystemMessage(object systemMessage)
    {
        var message = DartRuntimePrimitives.ConvertMap<string, object>(
            (System.Collections.IDictionary)systemMessage
        );
        var type = ((string?)message.GetValueOrDefault("type"))!;
        switch (type)
        {
            case var __case6961 when Equals(__case6961, "memoryPressure"):
            {
                handleMemoryPressure();
                break;
            }
        }
        return;
    }

    public virtual void initLicenses()
    {
        LicenseRegistry.addLicense(_addLicenses);
    }

    internal virtual Stream<LicenseEntry> _addLicenses()
    {
        StreamController<LicenseEntry> controller = default!;
        controller = new StreamController<LicenseEntry>(onListen: async () =>
        {
            string rawLicenses = default!;
            if (ConstantsLibrary.kIsWeb)
            {
                rawLicenses = await Asset_bundleLibrary.rootBundle.loadString(
                    "NOTICES",
                    cache: false
                );
            }
            else
            {
                ByteData licenseBytes = await Asset_bundleLibrary.rootBundle.load("NOTICES.Z");
                List<long> unzippedBytes = await IsolatesLibrary.compute<List<long>, List<long>>(
                    Dart_ioLibrary.gzip.decode,
                    licenseBytes.buffer.asUint8List(),
                    debugLabel: "decompressLicenses"
                );
                rawLicenses = await IsolatesLibrary.compute(
                    Dart_convertLibrary.utf8.decode,
                    unzippedBytes,
                    debugLabel: "utf8DecodeLicenses"
                );
            }
            List<LicenseEntry> licenses = await IsolatesLibrary.compute(
                _parseLicenses,
                rawLicenses,
                debugLabel: "parseLicenses"
            );
            licenses.forEach(controller.add);
            await controller.close();
        });
        return controller.stream;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal static List<LicenseEntry> _parseLicenses(string rawLicenses)
    {
        var licenseSeparator = $"\n{DartCoreExtensions.repeat("-", 80L)}\n";
        var licenses = new List<LicenseEntry>();
        foreach (string license in rawLicenses.Split(licenseSeparator))
        {
            int split = license.IndexOf("\n\n", StringComparison.Ordinal);
            licenses.Add(
                split >= 0
                    ? new LicenseEntryWithLineBreaks(
                        license[..split].Split('\n'),
                        license[(split + 2)..]
                    )
                    : new LicenseEntryWithLineBreaks([], license)
            );
        }
        return licenses;
    }

    protected override void initServiceExtensions()
    {
        base.initServiceExtensions();
        DartRuntimePrimitives.Assert(() =>
        {
            registerStringServiceExtension(
                name: ServicesServiceExtensions.evict.ToString(),
                getter: () => "",
                setter: (value) =>
                {
                    evict(value);
                }
            );
            return true;
        });
        if (!ConstantsLibrary.kReleaseMode)
        {
            registerBoolServiceExtension(
                name: ServicesServiceExtensions.profilePlatformChannels.ToString(),
                getter: () => DebugLibrary.debugProfilePlatformChannels,
                setter: (value) =>
                {
                    DebugLibrary.debugProfilePlatformChannels = value;
                }
            );
        }
    }

    public virtual void evict(string asset)
    {
        Asset_bundleLibrary.rootBundle.evict(asset);
    }

    public virtual void readInitialLifecycleStateFromNativeWindow()
    {
        var initialState = platformDispatcher.initialLifecycleState;
        if (lifecycleState is not null || string.IsNullOrEmpty(initialState))
        {
            return;
        }
        DartRuntimePrimitives.Observe(
            _handleLifecycleMessage(initialState),
            "ServicesBinding.initialLifecycleState"
        );
    }

    internal virtual async Future<string?> _handleLifecycleMessage(string? message)
    {
        AppLifecycleState? state = _parseAppLifecycleMessage(message!);
        List<AppLifecycleState> generated = _generateStateTransitions(
            lifecycleState,
            (state ?? throw new global::System.NullReferenceException("A required value was null."))
        );
        foreach (var stateChange in generated)
        {
            handleAppLifecycleStateChanged(stateChange);
            if (stateChange is AppLifecycleState.inactive or AppLifecycleState.hidden or AppLifecycleState.paused or AppLifecycleState.detached)
                _restorationManager.flushData();
            SystemChrome.handleAppLifecycleStateChanged(stateChange);
        }
        return null;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal virtual List<AppLifecycleState> _generateStateTransitions(
        AppLifecycleState? previousState,
        AppLifecycleState state
    )
    {
        if (previousState == state)
        {
            return new List<AppLifecycleState>();
        }
        var stateChanges = new List<AppLifecycleState>();
        if (previousState is null)
        {
            stateChanges.Add(state);
        }
        else
        {
            long previousStateIndex = Enum.GetValues<AppLifecycleState>()
                .ToList()
                .IndexOf(
                    (
                        previousState
                        ?? throw new global::System.NullReferenceException(
                            "A required value was null."
                        )
                    )
                );
            long stateIndex = Enum.GetValues<AppLifecycleState>().ToList().IndexOf(state);
            DartRuntimePrimitives.Assert(() => previousStateIndex != -1L);
            DartRuntimePrimitives.Assert(() => stateIndex != -1L);
            if (state == AppLifecycleState.detached)
            {
                for (
                    long i = previousStateIndex + 1L;
                    i < Enum.GetValues<AppLifecycleState>().ToList().Count;
                    ++i
                )
                {
                    stateChanges.Add(Enum.GetValues<AppLifecycleState>().ToList()[(int)i]);
                }
                stateChanges.Add(AppLifecycleState.detached);
            }
            else
            {
                if (previousStateIndex > stateIndex)
                {
                    for (var i = stateIndex; i < previousStateIndex; ++i)
                    {
                        stateChanges.Insert(
                            checked((int)0L),
                            Enum.GetValues<AppLifecycleState>().ToList()[(int)i]
                        );
                    }
                }
                else
                {
                    for (long i = previousStateIndex + 1L; i <= stateIndex; ++i)
                    {
                        stateChanges.Add(Enum.GetValues<AppLifecycleState>().ToList()[(int)i]);
                    }
                }
            }
        }
        DartRuntimePrimitives.Assert(() =>
        {
            var starting = previousState;
            foreach (var ending in stateChanges)
            {
                if (!_debugVerifyLifecycleChange(starting, ending))
                {
                    return false;
                }
                starting = ending;
            }
            return true;
        });
        return stateChanges;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal static bool _debugVerifyLifecycleChange(
        AppLifecycleState? starting,
        AppLifecycleState ending
    )
    {
        if (starting is null)
        {
            return true;
        }
        if (starting == ending)
        {
            return false;
        }
        return starting switch
        {
            var __case13833 when (__case13833 == AppLifecycleState.resumed) => (
                ending == AppLifecycleState.inactive
            ),
            var __case13906 when (__case13906 == AppLifecycleState.detached) => ending
                == AppLifecycleState.resumed
                || ending == AppLifecycleState.paused,
            var __case14025 when (__case14025 == AppLifecycleState.inactive) => ending
                == AppLifecycleState.resumed
                || ending == AppLifecycleState.hidden,
            var __case14144 when (__case14144 == AppLifecycleState.hidden) => ending
                == AppLifecycleState.paused
                || ending == AppLifecycleState.inactive,
            var __case14262 when (__case14262 == AppLifecycleState.paused) => ending
                == AppLifecycleState.hidden
                || ending == AppLifecycleState.detached,
            _ => throw new InvalidOperationException(
                "Switch expression did not handle the supplied value."
            ),
        };
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    internal virtual async Future _handleAccessibilityMessage(object accessibilityMessage)
    {
        DartMap<string, object> message = DartRuntimePrimitives
            .ConvertMap<object?, object?>((System.Collections.IDictionary)accessibilityMessage)
            .cast<string, object>();
        var type = ((string?)message.GetValueOrDefault("type"))!;
        switch (type)
        {
            case var __case14829 when Equals(__case14829, "didGainFocus"):
            {
                accessibilityFocus.value = message.GetValueOrDefault("nodeId") is long nodeId
                    ? nodeId
                    : throw new FormatException("Accessibility focus requires an integer nodeId.");
                break;
            }
        }
        return;
    }

    public virtual void handleViewFocusChanged(ViewFocusEvent @event) { }

    internal virtual async Future<object> _handlePlatformMessage(MethodCall methodCall)
    {
        string method = methodCall.method;
        switch (method)
        {
            case var __case15705 when Equals(__case15705, "ContextMenu.onDismissSystemContextMenu"):
            {
                if (_systemContextMenuClient is null)
                {
                    DartRuntimePrimitives.Assert(() => false);
                    return default!;
                }
                _systemContextMenuClient!.handleSystemHide();
                _systemContextMenuClient = null;
                break;
            }
            case var __case16083 when Equals(__case16083, "ContextMenu.onPerformCustomAction"):
            {
                if (_systemContextMenuClient is null)
                {
                    DartRuntimePrimitives.Assert(() => false);
                    return default!;
                }
                var args = ((List<object>?)methodCall.arguments)!;
                var callbackId = ((string?)args[(int)1L])!;
                _systemContextMenuClient!.handleCustomContextMenuAction(callbackId);
                break;
            }
            case var __case16642 when Equals(__case16642, "SystemChrome.systemUIChange"):
            {
                var argsLocal = ((List<object>?)methodCall.arguments)!;
                if (_systemUiChangeCallback is { } callback)
                {
                    await callback((bool)argsLocal[0]);
                }

                break;
            }
            case var __case16806 when Equals(__case16806, "System.requestAppExit"):
            {
                return new DartMap<string, object>
                {
                    ["response"] = (await handleRequestAppExit()).ToString(),
                };
            }
            default:
            {
                throw new AssertionError($"Method \"{method}\" not handled.");
            }
        }
        return null!;
    }

    internal static AppLifecycleState? _parseAppLifecycleMessage(string message)
    {
        return message switch
        {
            var __case17111 when Equals(__case17111, "AppLifecycleState.resumed") =>
                AppLifecycleState.resumed,
            var __case17175 when Equals(__case17175, "AppLifecycleState.inactive") =>
                AppLifecycleState.inactive,
            var __case17241 when Equals(__case17241, "AppLifecycleState.hidden") =>
                AppLifecycleState.hidden,
            var __case17303 when Equals(__case17303, "AppLifecycleState.paused") =>
                AppLifecycleState.paused,
            var __case17365 when Equals(__case17365, "AppLifecycleState.detached") =>
                AppLifecycleState.detached,
            _ => null,
        };
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual async Future<AppExitResponse> handleRequestAppExit()
    {
        return DorotiUiLibrary.AppExitResponse.exit;
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual async Future<AppExitResponse> exitApplication(
        AppExitType exitType,
        long exitCode = 0
    )
    {
        DartMap<string, object?>? result = await SystemChannels.platform.invokeMethod<
            DartMap<string, object?>
        >(
            "System.exitApplication",
            new DartMap<string, object?> { ["type"] = exitType.ToString(), ["exitCode"] = exitCode }
        );
        if (result is null)
        {
            return DorotiUiLibrary.AppExitResponse.cancel;
        }
        switch (result.GetValueOrDefault("response"))
        {
            case var __case21059 when Equals(__case21059, "cancel"):
            {
                return DorotiUiLibrary.AppExitResponse.cancel;
            }
            case var __case21122 when Equals(__case21122, "exit"):
            default:
            {
                return DorotiUiLibrary.AppExitResponse.exit;
            }
        }
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual RestorationManager restorationManager => _restorationManager;

    public virtual RestorationManager createRestorationManager()
    {
        return new RestorationManager();
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual void setSystemUiChangeCallback(Func<bool, Future>? callback)
    {
        _ = _systemUiChangeCallback = callback;
    }

    public virtual async Future initializationComplete()
    {
        await SystemChannels.platform.invokeMethod<object>("System.initializationComplete");
    }

    public static SystemContextMenuClient? systemContextMenuClient
    {
        set
        {
            var client = value;
            instance._systemContextMenuClient = client;
        }
    }
}

public delegate Future SystemUiChangeCallback(bool systemOverlaysAreVisible);

internal class _DefaultBinaryMessenger : BinaryMessenger
{
    internal _DefaultBinaryMessenger() { }

    public virtual async Future handlePlatformMessage(
        string channel,
        ByteData? data,
        Action<ByteData?>? callback
    )
    {
        DartRuntimePrimitives.Observe(
            DorotiUiLibrary.channelBuffers.push(channel, data, (data) => callback?.Invoke(data)),
            "BinaryMessenger.handlePlatformMessage"
        );
    }

    public virtual async Future<ByteData?> send(string channel, ByteData? message)
    {
        var view = Doroti.Ui.PlatformDispatcher.instance.RequireInvocationView(
            DorotiUiInvocation.Managed("BinaryMessenger.send"));
        var response = await view.SendPlatformMessageAsync(channel, message?.asMemory(),
            DorotiUiInvocation.Managed("BinaryMessenger.send"));
        return response is null ? null : (ByteData)response.Value;
    }

    public virtual void setMessageHandler(
        string channel,
        Func<ByteData?, Future<ByteData?>?>? handler
    )
    {
        if (handler is null)
        {
            DorotiUiLibrary.channelBuffers.clearListener(channel);
        }
        else
        {
            DorotiUiLibrary.channelBuffers.setListener(
                channel,
                async (data, callback) =>
                {
                    ByteData? response = default!;
                    try
                    {
                        response = handler(data) is { } handling ? await handling : null;
                    }
                    catch (Exception exception)
                    {
                        var stack = new System.Diagnostics.StackTrace();
                        FlutterError.reportError(
                            new FlutterErrorDetails(
                                exception: exception,
                                stack: stack,
                                library: "services library",
                                context: new ErrorDescription("during a platform message callback")
                            )
                        );
                    }
                    finally
                    {
                        callback(response);
                    }
                }
            );
        }
    }
}

public abstract class SystemContextMenuClient
{
    public abstract void handleSystemHide();
    public abstract void handleCustomContextMenuAction(string actionId);
}
