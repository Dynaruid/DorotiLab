using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using M = Doroti.Material;

namespace MaterialSample;

internal sealed class SettingsPage : StatefulWidget
{
    public override IState createState() => new PageState();

    private sealed class PageState : State<SettingsPage>
    {
        private DorotiView? _view;
        private Future<WebRuntimeStatus>? _webStatus;

        public override void didChangeDependencies()
        {
            base.didChangeDependencies();
            if (!OperatingSystem.IsBrowser())
                return;

            var view = View.of(context);
            if (!ReferenceEquals(_view, view))
            {
                _view = view;
                _webStatus = Future<WebRuntimeStatus>.fromTask(ReadWebStatusAsync(view));
            }
        }

        public override Widget build(BuildContext context) =>
            OperatingSystem.IsBrowser()
                ? new FutureBuilder<WebRuntimeStatus>(future: _webStatus, builder: BuildWeb)
                : BuildNative(context);
    }

    private static async Task<WebRuntimeStatus> ReadWebStatusAsync(DorotiView view)
    {
        var response = await view.SendPlatformMessageAsync(
            "doroti.example/runtime-status",
            data: null,
            invocation: DorotiUiInvocation.Managed("Testbed Settings")
        );
        if (response is not { } bytes)
            throw new InvalidDataException("The browser returned no runtime status.");

        return JsonSerializer.Deserialize(bytes.Span, WebRuntimeStatusJsonContext.Default.WebRuntimeStatus)
            ?? throw new InvalidDataException("The browser returned an empty runtime status.");
    }

    private static Widget BuildWeb(BuildContext context, AsyncSnapshot<WebRuntimeStatus> snapshot)
    {
        if (snapshot.hasError)
        {
            var message = snapshot.error is Exception error ? error.Message : snapshot.error?.ToString();
            return SettingsList([Status("Browser status unavailable", message ?? "Unknown error")]);
        }

        var web = snapshot.data;
        return SettingsList(
            [
                Heading(context, "Isolation"),
                Status("Cross-origin isolation", FormatFlag(web?.CrossOriginIsolated)),
                Status("Secure context", FormatFlag(web?.SecureContext)),
                Status("SharedArrayBuffer", FormatFlag(web?.SharedMemoryAvailable, "Available", "Unavailable")),
                new M.Divider(),
                Heading(context, "Rendering"),
                Status("Requested renderer", web?.RequestedRenderer ?? "Pending"),
                Status("Active renderer", web?.ActiveRenderer ?? "Pending"),
                Status("Worker isolation", FormatFlag(web?.WorkerIsolated)),
                Status("WASM execution mode", web?.ExecutionMode ?? "Pending"),
                Status("WASM heap", FormatFlag(web?.SharedHeap, "Shared", "Unshared")),
            ]
        );
    }

    private static Widget BuildNative(BuildContext context)
    {
        var view = View.of(context);
        var renderer = view.GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene);
        return SettingsList(
            [
                Heading(context, "Native runtime"),
                Status("Host", view.hostDisplayName ?? "Unavailable"),
                Status("Operating system", RuntimeInformation.OSDescription),
                Status(".NET runtime", RuntimeInformation.FrameworkDescription),
                Status("Process architecture", RuntimeInformation.ProcessArchitecture.ToString()),
                Status("Host target", view.targetIdentity),
                new M.Divider(),
                Heading(context, "Rendering"),
                Status("Active renderer", renderer?.Features.Backend ?? "Unavailable"),
            ]
        );
    }

    private static Widget SettingsList(List<Widget> children) =>
        new ListView(
            primary: false,
            padding: EdgeInsets.CreateAll(12),
            children:
            [
                new Align(
                    alignment: Alignment.topLeft,
                    child: new ConstrainedBox(
                        constraints: new BoxConstraints(maxWidth: 560),
                        child: new Column(
                            mainAxisSize: MainAxisSize.min,
                            crossAxisAlignment: CrossAxisAlignment.stretch,
                            children: children
                        )
                    )
                ),
            ]
        );

    private static Widget Heading(BuildContext context, string label) =>
        new Padding(
            padding: EdgeInsets.CreateFromLTRB(16, 16, 16, 4),
            child: new Semantics(
                header: true,
                child: new Text(label, style: M.Theme.of(context).textTheme.titleMedium)
            )
        );

    private static Widget Status(string label, string value) =>
        new M.ListTile(title: new Text(label), subtitle: new Text(value));

    private static string FormatFlag(bool? value, string enabled = "Enabled", string disabled = "Disabled") => value switch
    {
        true => enabled,
        false => disabled,
        null => "Pending",
    };
}

internal sealed record WebRuntimeStatus(
    bool CrossOriginIsolated,
    bool SecureContext,
    bool SharedMemoryAvailable,
    string? RequestedRenderer,
    string? ActiveRenderer,
    bool? WorkerIsolated,
    string? ExecutionMode,
    bool? SharedHeap
);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WebRuntimeStatus))]
internal sealed partial class WebRuntimeStatusJsonContext : JsonSerializerContext;
