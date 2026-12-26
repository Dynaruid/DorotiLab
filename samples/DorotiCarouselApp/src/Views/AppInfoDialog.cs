using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;
using DorotiCarouselApp.Views.Components;

namespace DorotiCarouselApp.Views;

/// <summary>Describes the app and the environment it is running in.</summary>
internal sealed class AppInfoDialog : StatefulWidget
{
    public static void Show(BuildContext context) =>
        _ = Doroti.Material.DialogLibrary.showDialog<object>(context, _ => new AppInfoDialog(),
            barrierLabel: "Close app info", presentation: WindowPresentation.Overlay);

    public override IState createState() => new InfoState();

    private sealed class InfoState : State<AppInfoDialog>
    {
        private DorotiView? _view;
        private Future<WebRuntimeStatus>? _webStatus;

        public override void didChangeDependencies()
        {
            base.didChangeDependencies();
            if (!OperatingSystem.IsBrowser()) return;

            var view = View.of(context);
            if (ReferenceEquals(_view, view)) return;

            _view = view;
            _webStatus = Future<WebRuntimeStatus>.fromTask(ReadWebStatusAsync(view));
        }

        public override Widget build(BuildContext context) => new AlertDialog(
            backgroundColor: new Color(0xff1c1d22), surfaceTintColor: new Color(0x00000000),
            shape: new RoundedRectangleBorder(borderRadius: BorderRadius.CreateCircular(22),
                side: new BorderSide(color: new Color(0x46fffaf0), width: 0.65)),
            insetPadding: EdgeInsets.CreateAll(24),
            contentPadding: EdgeInsets.CreateFromLTRB(24, 16, 24, 0),
            actionsPadding: EdgeInsets.CreateFromLTRB(12, 4, 12, 12),
            title: CarouselChrome.Label("App info", 22, FontWeight.w500, spacing: -0.4),
            content: new SizedBox(width: 400, child: new SingleChildScrollView(child: OperatingSystem.IsBrowser()
                ? new FutureBuilder<WebRuntimeStatus>(future: _webStatus, builder: (_, snapshot) => Sections(WebSections(snapshot)))
                : Sections(NativeSections(View.of(context))))),
            actions: [CarouselChrome.Button("Close", () => Navigator.pop<object>(context), "close-app-info", Icons.close)]);
    }

    // The page owns the renderer and isolation state, so web/src/plugins/runtime-status.ts reports it.
    private static async Task<WebRuntimeStatus> ReadWebStatusAsync(DorotiView view)
    {
        var response = await view.SendPlatformMessageAsync("doroti.example/runtime-status", data: null,
            invocation: DorotiUiInvocation.Managed("Carousel App Info"));
        if (response is not { } bytes)
            throw new InvalidDataException("The browser returned no runtime status.");

        return JsonSerializer.Deserialize(bytes.Span, WebRuntimeStatusJsonContext.Default.WebRuntimeStatus)
            ?? throw new InvalidDataException("The browser returned an empty runtime status.");
    }

    private static Widget[] WebSections(AsyncSnapshot<WebRuntimeStatus> snapshot)
    {
        if (snapshot.hasError)
        {
            var message = snapshot.error is Exception error ? error.Message : snapshot.error?.ToString();
            return [Section("WEB RUNTIME", Entry("Browser status unavailable", message ?? "Unknown error"))];
        }

        var web = snapshot.data;
        return
        [
            Section("ISOLATION",
                Entry("Cross-origin isolation", FormatFlag(web?.CrossOriginIsolated)),
                Entry("Secure context", FormatFlag(web?.SecureContext)),
                Entry("SharedArrayBuffer", FormatFlag(web?.SharedMemoryAvailable, "Available", "Unavailable"))),
            Section("RENDERING",
                Entry("Requested renderer", web?.RequestedRenderer ?? "Pending"),
                Entry("Active renderer", web?.ActiveRenderer ?? "Pending"),
                Entry("Worker isolation", FormatFlag(web?.WorkerIsolated)),
                Entry("WASM execution mode", web?.ExecutionMode ?? "Pending"),
                Entry("WASM heap", FormatFlag(web?.SharedHeap, "Shared", "Unshared"))),
        ];
    }

    private static Widget[] NativeSections(DorotiView view)
    {
        var renderer = view.GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene);
        return
        [
            Section("NATIVE RUNTIME",
                Entry("Host", view.hostDisplayName ?? "Unavailable"),
                Entry("Operating system", RuntimeInformation.OSDescription),
                Entry(".NET runtime", RuntimeInformation.FrameworkDescription),
                Entry("Process architecture", RuntimeInformation.ProcessArchitecture.ToString()),
                Entry("Host target", view.targetIdentity)),
            Section("RENDERING", Entry("Active renderer", renderer?.Features.Backend ?? "Unavailable")),
        ];
    }

    private static Widget Sections(Widget[] runtime) => Stacked(
    [
        .. runtime,
        Section("ABOUT", Entry("Application", "DorotiCarouselApp"), Entry("Design", "Material")),
    ]);

    private static Widget Section(string title, params Widget[] entries) => new Padding(
        padding: EdgeInsets.CreateOnly(bottom: 14), child: Stacked(
        [
            new Semantics(header: true, child: CarouselChrome.Label(title, 11, FontWeight.w600, CarouselChrome.Muted, spacing: 0.8)),
            new Divider(height: 14, thickness: 0.65, color: new Color(0x46fffaf0)),
            .. entries,
        ]));

    // Values go under the label and may wrap: some are too long to sit beside it on a phone.
    private static Widget Entry(string label, string value) => new Padding(
        padding: EdgeInsets.CreateSymmetric(vertical: 5), child: Stacked(
        [
            CarouselChrome.Label(label, 12, color: CarouselChrome.Muted),
            new SizedBox(height: 2),
            CarouselChrome.Label(value, 15),
        ]));

    private static Widget Stacked(List<Widget> children) => new Column(
        mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children: children);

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
    bool? SharedHeap);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WebRuntimeStatus))]
internal sealed partial class WebRuntimeStatusJsonContext : JsonSerializerContext;
