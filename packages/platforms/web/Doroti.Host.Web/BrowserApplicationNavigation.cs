using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Doroti.Hosting;
using Doroti.Ui;

namespace Doroti.Host.Web;

[SupportedOSPlatform("browser")]
internal static partial class BrowserInterop
{
    [JSImport("prepareApplicationNavigation", Module)]
    internal static partial Task PrepareApplicationNavigation(string? restorationId);
    [JSImport("openApplicationNavigation", Module)]
    internal static partial string? OpenApplicationNavigation(int hostId, string? restorationId);
    [JSImport("reportApplicationRoute", Module)]
    internal static partial void ReportApplicationRoute(int hostId, string route, string? state, bool replace);
    [JSImport("selectApplicationHistory", Module)]
    internal static partial void SelectApplicationHistory(int hostId, bool singleEntry);
    [JSImport("exitApplicationNavigation", Module)]
    internal static partial void ExitApplicationNavigation(int hostId);
    [JSImport("saveApplicationRestoration", Module)]
    internal static partial string? SaveApplicationRestoration(int hostId, string checkpoint);
    [JSImport("closeApplicationNavigation", Module)]
    internal static partial void CloseApplicationNavigation(int hostId);
    [JSExport]
    internal static void DispatchApplicationNavigation(int hostId, string json) => BrowserApplicationNavigation.Dispatch(hostId, json);
    [JSExport]
    internal static void DispatchApplicationPersistenceFailure(int hostId, string message) => BrowserApplicationNavigation.PersistenceFailed(hostId, message);
}

[SupportedOSPlatform("browser")]
internal sealed class BrowserApplicationNavigation : IDisposable
{
    private static readonly Dictionary<int, BrowserApplicationNavigation> Owners = [];
    internal static bool HasOwner => Owners.Count != 0;
    private readonly int _hostId;
    private DorotiView? _view;
    public ApplicationNavigationHost Navigation { get; }
    private BrowserApplicationNavigation(int hostId, ApplicationNavigationOptions options, JsonElement initial)
    {
        _hostId = hostId;
        Navigation = new(initial.GetProperty("location").GetString(), initial.GetProperty("checkpoint").GetString(),
            options.RestorationId is null ? null : checkpoint =>
            {
                var error = BrowserInterop.SaveApplicationRestoration(hostId, checkpoint);
                if (error is not null) throw new IOException(error);
            }, (route, state, replace) => BrowserInterop.ReportApplicationRoute(hostId, route, state, replace),
            initial.GetProperty("state").GetString(), ApplicationActivationSource.BrowserHistory);
        Owners.Add(hostId, this);
    }
    public static BrowserApplicationNavigation? Create(int hostId, ApplicationNavigationOptions options)
    {
        var json = BrowserInterop.OpenApplicationNavigation(hostId, options.RestorationId);
        if (json is null) return null;
        try
        {
            using var initial = JsonDocument.Parse(json);
            return new(hostId, options, initial.RootElement);
        }
        catch { BrowserInterop.CloseApplicationNavigation(hostId); throw; }
    }
    public void Attach(DorotiView view) => _view = view;
    public static void PersistenceFailed(int hostId, string message)
    {
        if (Owners.TryGetValue(hostId, out var owner))
            owner.Navigation.ReportPersistenceFailure(message);
    }
    public static void Dispatch(int hostId, string json)
    {
        if (!Owners.TryGetValue(hostId, out var owner)) return;
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.TryGetProperty("kind", out var kind) && kind.GetString() is "pop" or "push")
        {
            if (owner._view is { } navigationView)
            {
                var method = kind.GetString() == "pop" ? "popRoute" : "pushRoute";
                var location = method == "pushRoute" ? root.GetProperty("location").GetString() : null;
                Doroti.Runtime.ByteData data = (ReadOnlyMemory<byte>)BrowserJson.Bytes(
                    (method, location),
                    static (writer, call) =>
                    {
                        writer.WriteStartObject();
                        writer.WriteString("method", call.method);
                        writer.WriteString("args", call.location);
                        writer.WriteEndObject();
                    });
                navigationView.DispatchPlatformEvent(() => Doroti.Runtime.DartRuntimePrimitives.ObserveTask(
                    navigationView.platformDispatcher.channelBuffers.push("flutter/navigation", data, _ => { }).asTask(),
                    "Browser navigation"));
            }
            return;
        }
        var activation = new ApplicationActivation(root.GetProperty("id").GetString()!,
            root.GetProperty("location").GetString()!, ApplicationActivationSource.BrowserHistory, false,
            root.GetProperty("state").GetString());
        if (owner._view is { } view) view.DispatchPlatformEvent(() => owner.Navigation.Activate(activation));
        else owner.Navigation.Activate(activation);
    }
    public void Dispose()
    {
        if (!Owners.Remove(_hostId)) return;
        _view = null;
        Navigation.Dispose();
        BrowserInterop.CloseApplicationNavigation(_hostId);
    }
}
