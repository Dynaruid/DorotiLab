// <doroti-reviewed-framework-source />
// Flutter 56b8e1a8: packages/flutter/lib/src/services/system_chrome.dart
using Doroti.Runtime;
using Doroti.Ui;

namespace Doroti.Framework.Services;

public enum DeviceOrientation
{
    portraitUp,
    landscapeLeft,
    portraitDown,
    landscapeRight,
}

public class ApplicationSwitcherDescription
{
    public virtual string? label { get; private set; }
    public virtual long? primaryColor { get; private set; }

    public ApplicationSwitcherDescription(string? label = null, long? primaryColor = null)
    {
        this.label = label;
        this.primaryColor = primaryColor;
    }
}

public enum SystemUiOverlay
{
    top,
    bottom,
}

public enum SystemUiMode
{
    leanBack,
    immersive,
    immersiveSticky,
    edgeToEdge,
    manual,
}

public class SystemUiOverlayStyle : Diagnosticable
{
    public virtual Color? systemNavigationBarColor { get; private set; }
    public virtual Color? systemNavigationBarDividerColor { get; private set; }
    public virtual Brightness? systemNavigationBarIconBrightness { get; private set; }
    public virtual bool? systemNavigationBarContrastEnforced { get; private set; }
    public virtual Color? statusBarColor { get; private set; }
    public virtual Brightness? statusBarBrightness { get; private set; }
    public virtual Brightness? statusBarIconBrightness { get; private set; }
    public virtual bool? systemStatusBarContrastEnforced { get; private set; }
    public static SystemUiOverlayStyle light = new SystemUiOverlayStyle(
        systemNavigationBarColor: new Color(4278190080L),
        systemNavigationBarIconBrightness: Brightness.light,
        statusBarIconBrightness: Brightness.light,
        statusBarBrightness: Brightness.dark
    );
    public static SystemUiOverlayStyle dark = new SystemUiOverlayStyle(
        systemNavigationBarColor: new Color(4278190080L),
        systemNavigationBarIconBrightness: Brightness.light,
        statusBarIconBrightness: Brightness.dark,
        statusBarBrightness: Brightness.light
    );

    public SystemUiOverlayStyle(
        Color? systemNavigationBarColor = null,
        Color? systemNavigationBarDividerColor = null,
        Brightness? systemNavigationBarIconBrightness = null,
        bool? systemNavigationBarContrastEnforced = null,
        Color? statusBarColor = null,
        Brightness? statusBarBrightness = null,
        Brightness? statusBarIconBrightness = null,
        bool? systemStatusBarContrastEnforced = null
    )
    {
        this.systemNavigationBarColor = systemNavigationBarColor;
        this.systemNavigationBarDividerColor = systemNavigationBarDividerColor;
        this.systemNavigationBarIconBrightness = systemNavigationBarIconBrightness;
        this.systemNavigationBarContrastEnforced = systemNavigationBarContrastEnforced;
        this.statusBarColor = statusBarColor;
        this.statusBarBrightness = statusBarBrightness;
        this.statusBarIconBrightness = statusBarIconBrightness;
        this.systemStatusBarContrastEnforced = systemStatusBarContrastEnforced;
    }

    internal virtual DartMap<string, object?> _toMap()
    {
        return new DartMap<string, object?>
        {
            ["systemNavigationBarColor"] = systemNavigationBarColor?.value,
            ["systemNavigationBarDividerColor"] = systemNavigationBarDividerColor?.value,
            ["systemStatusBarContrastEnforced"] = systemStatusBarContrastEnforced,
            ["statusBarColor"] = statusBarColor?.value,
            ["statusBarBrightness"] = statusBarBrightness?.ToString(),
            ["statusBarIconBrightness"] = statusBarIconBrightness?.ToString(),
            ["systemNavigationBarIconBrightness"] = systemNavigationBarIconBrightness?.ToString(),
            ["systemNavigationBarContrastEnforced"] = systemNavigationBarContrastEnforced,
        };
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public virtual SystemUiOverlayStyle copyWith(
        Color? systemNavigationBarColor = null,
        Color? systemNavigationBarDividerColor = null,
        bool? systemNavigationBarContrastEnforced = null,
        Color? statusBarColor = null,
        Brightness? statusBarBrightness = null,
        Brightness? statusBarIconBrightness = null,
        bool? systemStatusBarContrastEnforced = null,
        Brightness? systemNavigationBarIconBrightness = null
    )
    {
        return new SystemUiOverlayStyle(
            systemNavigationBarColor: systemNavigationBarColor ?? this.systemNavigationBarColor,
            systemNavigationBarDividerColor: systemNavigationBarDividerColor
                ?? this.systemNavigationBarDividerColor,
            systemNavigationBarContrastEnforced: systemNavigationBarContrastEnforced
                ?? this.systemNavigationBarContrastEnforced,
            statusBarColor: statusBarColor ?? this.statusBarColor,
            statusBarIconBrightness: statusBarIconBrightness ?? this.statusBarIconBrightness,
            statusBarBrightness: statusBarBrightness ?? this.statusBarBrightness,
            systemStatusBarContrastEnforced: systemStatusBarContrastEnforced
                ?? this.systemStatusBarContrastEnforced,
            systemNavigationBarIconBrightness: systemNavigationBarIconBrightness
                ?? this.systemNavigationBarIconBrightness
        );
        throw new InvalidOperationException("Control flow completed without returning a value.");
    }

    public override int GetHashCode() =>
        FoundationRuntimePorts.ObjectHash(
            systemNavigationBarColor,
            systemNavigationBarDividerColor,
            systemNavigationBarContrastEnforced,
            statusBarColor,
            statusBarBrightness,
            statusBarIconBrightness,
            systemStatusBarContrastEnforced,
            systemNavigationBarIconBrightness
        );

    public override bool Equals(object? other)
    {
        var __other = other as SystemUiOverlayStyle;
        if (__other is null)
        {
            return false;
        }

        if (!Equals(__other.GetType(), GetType()))
        {
            return false;
        }
        return (__other is SystemUiOverlayStyle)
            && Equals(__other.systemNavigationBarColor, systemNavigationBarColor)
            && Equals(__other.systemNavigationBarDividerColor, systemNavigationBarDividerColor)
            && (__other.systemNavigationBarContrastEnforced == systemNavigationBarContrastEnforced)
            && Equals(__other.statusBarColor, statusBarColor)
            && __other.statusBarIconBrightness == statusBarIconBrightness
            && __other.statusBarBrightness == statusBarBrightness
            && (__other.systemStatusBarContrastEnforced == systemStatusBarContrastEnforced)
            && __other.systemNavigationBarIconBrightness == systemNavigationBarIconBrightness;
    }

    public virtual void debugFillProperties(DiagnosticPropertiesBuilder properties)
    {
        DiagnosticableDefaults.debugFillProperties(properties);
        properties.Add(
            new DiagnosticsProperty<Color>("systemNavigationBarColor", systemNavigationBarColor)
        );
        properties.Add(
            new DiagnosticsProperty<Color>(
                "systemNavigationBarDividerColor",
                systemNavigationBarDividerColor
            )
        );
        properties.Add(
            new DiagnosticsProperty<Brightness>(
                "systemNavigationBarIconBrightness",
                systemNavigationBarIconBrightness
            )
        );
        properties.Add(
            new DiagnosticsProperty<bool>(
                "systemNavigationBarContrastEnforced",
                systemNavigationBarContrastEnforced
            )
        );
        properties.Add(new DiagnosticsProperty<Color>("statusBarColor", statusBarColor));
        properties.Add(
            new DiagnosticsProperty<Brightness>("statusBarBrightness", statusBarBrightness)
        );
        properties.Add(
            new DiagnosticsProperty<Brightness>("statusBarIconBrightness", statusBarIconBrightness)
        );
        properties.Add(
            new DiagnosticsProperty<bool>(
                "systemStatusBarContrastEnforced",
                systemStatusBarContrastEnforced
            )
        );
    }
}

public static partial class System_chromeLibrary
{
    internal static List<string> _stringify<T>(List<T> list) =>
        list.Select((item) => item?.ToString() ?? "null").ToList();
}

public abstract class SystemChrome
{
    private sealed class OverlayState
    {
        internal SystemUiOverlayStyle? Pending;
        internal SystemUiOverlayStyle? Latest;
    }
    private static readonly ViewLocal<OverlayState> _overlayStates = new(() => new());

    public static async Future setPreferredOrientations(List<DeviceOrientation> orientations)
    {
        await SystemChannels.platform.invokeMethod<object?>(
            "SystemChrome.setPreferredOrientations",
            System_chromeLibrary._stringify(orientations)
        );
    }

    public static async Future setApplicationSwitcherDescription(
        ApplicationSwitcherDescription description
    )
    {
        await SystemChannels.platform.invokeMethod<object?>(
            "SystemChrome.setApplicationSwitcherDescription",
            new DartMap<string, object?>
            {
                ["label"] = description.label,
                ["primaryColor"] = description.primaryColor,
            }
        );
    }

    public static async Future setEnabledSystemUIMode(
        SystemUiMode mode,
        List<SystemUiOverlay>? overlays = null
    )
    {
        if (mode != SystemUiMode.manual)
        {
            await SystemChannels.platform.invokeMethod<object?>(
                "SystemChrome.setEnabledSystemUIMode",
                mode.ToString()
            );
        }
        else
        {
            DartRuntimePrimitives.Assert(() =>
                mode == SystemUiMode.manual && (overlays is not null)
            );
            await SystemChannels.platform.invokeMethod<object?>(
                "SystemChrome.setEnabledSystemUIOverlays",
                System_chromeLibrary._stringify(overlays!)
            );
        }
    }

    public static async Future setSystemUIChangeCallback(Func<bool, Future>? callback)
    {
        ServicesBinding.instance.setSystemUiChangeCallback(callback);
        if (callback is not null)
        {
            await SystemChannels.platform.invokeMethod<object?>(
                "SystemChrome.setSystemUIChangeListener"
            );
        }
    }

    public static async Future restoreSystemUIOverlays()
    {
        await SystemChannels.platform.invokeMethod<object?>("SystemChrome.restoreSystemUIOverlays");
    }

    public static void setSystemUIOverlayStyle(SystemUiOverlayStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        var state = _overlayStates.Value;
        var view = PlatformDispatcher.instance.RequireInvocationView(
            DorotiUiInvocation.Managed("SystemChrome.setSystemUIOverlayStyle"));
        if (state.Pending is not null)
        {
            state.Pending = style;
            return;
        }
        if (Equals(style, state.Latest))
        {
            return;
        }
        state.Pending = style;
        DartAsyncRuntime.scheduleMicrotask(() =>
        {
            using var scope = view.EnterInvocationScope();
            DartRuntimePrimitives.Assert(() => state.Pending is not null);
            if (!Equals(state.Pending, state.Latest))
            {
                _ = SystemChannels
                    .platform.invokeMethod<object?>(
                        "SystemChrome.setSystemUIOverlayStyle",
                        state.Pending!._toMap()
                    )
                    .then(
                        (_) => { },
                        onError: (error, stack) =>
                        {
                            FlutterError.reportError(
                                new FlutterErrorDetails(
                                    exception: error,
                                    stack: stack,
                                    library: "services library",
                                    context: new ErrorDescription(
                                        "while setting the system UI overlay style"
                                    )
                                )
                            );
                        }
                    );
                state.Latest = state.Pending;
            }
            state.Pending = null;
        });
    }

    public static void handleAppLifecycleStateChanged(AppLifecycleState state)
    {
        if (state == AppLifecycleState.detached)
        {
            var overlayState = _overlayStates.Value;
            DartAsyncRuntime.scheduleMicrotask(() =>
            {
                overlayState.Latest = null;
            });
        }
    }

    public static SystemUiOverlayStyle? latestStyle => _overlayStates.Value.Latest;
}
