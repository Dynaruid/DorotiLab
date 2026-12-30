using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Doroti.Cupertino;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;

namespace DorotiCupertinoApp2;

/// <summary>Settings sections that describe the environment the app is running in.</summary>
internal sealed class RuntimeInfo : StatefulWidget
{
    public override IState createState() => new RuntimeInfoState();
}

internal sealed class RuntimeInfoState : State<RuntimeInfo>
{
    private const string AutoRenderer = "auto";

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

    // The page owns the renderer and isolation state, so web/src/plugins/runtime-status.ts reports it.
    private static async Task<WebRuntimeStatus> ReadWebStatusAsync(DorotiView view)
    {
        var response = await view.SendPlatformMessageAsync(
            "doroti.example/runtime-status",
            data: null,
            invocation: DorotiUiInvocation.Managed("Cupertino Settings"));
        if (response is not { } bytes)
            throw new InvalidDataException("The browser returned no runtime status.");

        return JsonSerializer.Deserialize(bytes.Span, WebRuntimeStatusJsonContext.Default.WebRuntimeStatus)
            ?? throw new InvalidDataException("The browser returned an empty runtime status.");
    }

    private Widget BuildWeb(BuildContext context, AsyncSnapshot<WebRuntimeStatus> snapshot)
    {
        if (snapshot.hasError)
        {
            var message = snapshot.error is Exception error ? error.Message : snapshot.error?.ToString();
            return Sections(CupertinoSampleState.Section("WEB RUNTIME",
                Row("Browser status unavailable", message ?? "Unknown error")));
        }

        var web = snapshot.data;
        var sections = new List<Widget>
        {
            CupertinoSampleState.Section("ISOLATION",
                Row("Cross-origin isolation", FormatFlag(web?.CrossOriginIsolated)),
                Row("Secure context", FormatFlag(web?.SecureContext)),
                Row("SharedArrayBuffer", FormatFlag(web?.SharedMemoryAvailable, "Available", "Unavailable"))),
        };
        if (web is not null)
            sections.Add(CupertinoSampleState.Section("RENDERER (RELOADS THE APP)", RendererMenu(context, web)));
        sections.Add(CupertinoSampleState.Section("RENDERING",
            Row("Requested renderer", web?.RequestedRenderer ?? "Pending"),
            Row("Active renderer", web?.ActiveRenderer ?? "Pending"),
            Row("Worker isolation", FormatFlag(web?.WorkerIsolated)),
            Row("WASM execution mode", web?.ExecutionMode ?? "Pending"),
            Row("WASM heap", FormatFlag(web?.SharedHeap, "Shared", "Unshared"))));
        return Sections(sections.ToArray());
    }

    /// <summary>A row that shows the requested renderer and opens a pull-down menu of all of them.</summary>
    private Widget RendererMenu(BuildContext context, WebRuntimeStatus web)
    {
        var current = web.RequestedRenderer ?? AutoRenderer;
        var items = new List<Widget> { RendererItem(AutoRenderer, current, "App default", available: true) };
        foreach (var renderer in web.Renderers ?? [])
            items.Add(RendererItem(renderer.Name, current, renderer.Unavailable, renderer.Unavailable is null));

        return new CupertinoMenuAnchor(
            menuChildren: items,
            builder: (_, controller, _) => new CupertinoListTile(
                title: new Text("Renderer"),
                additionalInfo: new Text(current),
                trailing: new Icon(CupertinoIcons.chevron_up_chevron_down, size: 18,
                    color: CupertinoColors.secondaryLabel.resolveFrom(context)),
                onTap: () =>
                {
                    if (controller.isOpen)
                        controller.close();
                    else
                        controller.open();
                    return Task.CompletedTask;
                }));
    }

    // The note says why the renderer stands out or cannot be chosen.
    private Widget RendererItem(string renderer, string current, string? note, bool available) =>
        new CupertinoMenuItem(
            leading: renderer == current ? new Icon(CupertinoIcons.check_mark) : null,
            subtitle: note is null ? null : new Text(note),
            // The renderer in use only closes the menu.
            onPressed: renderer == current ? () => { } : available ? () => _ = ChooseRendererAsync(renderer) : null,
            child: new Text(renderer));

    // Nothing stores the choice: web/src/plugins/renderer-choice.ts opens the page again with it in the URL.
    private async Task ChooseRendererAsync(string renderer) =>
        await _view!.SendPlatformMessageAsync(
            "doroti.example/renderer-choice",
            JsonSerializer.SerializeToUtf8Bytes(renderer, WebRuntimeStatusJsonContext.Default.String),
            DorotiUiInvocation.Managed("Cupertino Settings"));

    private static Widget BuildNative(BuildContext context)
    {
        var view = View.of(context);
        var renderer = view.GetCapabilityOrDefault<ISceneHostCapability>(DorotiCapabilityIds.GraphicsScene);
        return Sections(
            CupertinoSampleState.Section("NATIVE RUNTIME",
                Row("Host", view.hostDisplayName ?? "Unavailable"),
                Row("Operating system", RuntimeInformation.OSDescription),
                Row(".NET runtime", RuntimeInformation.FrameworkDescription),
                Row("Process architecture", RuntimeInformation.ProcessArchitecture.ToString()),
                Row("Host target", view.targetIdentity)),
            CupertinoSampleState.Section("RENDERING",
                Row("Active renderer", renderer?.Features.Backend ?? "Unavailable")));
    }

    private static Widget Sections(params Widget[] sections) =>
        new Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: new List<Widget>(sections));

    // Values go under the label and may wrap: some are too long to sit beside it on a phone.
    private static Widget Row(string label, string value) =>
        new CupertinoListTile(
            padding: EdgeInsetsDirectional.CreateOnly(start: 20, top: 8, end: 14, bottom: 8),
            title: new Text(label),
            subtitle: new Text(value, maxLines: 3));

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
    WebRenderer[]? Renderers,
    bool? WorkerIsolated,
    string? ExecutionMode,
    bool? SharedHeap);

/// <summary>A renderer of this build. <see cref="Unavailable"/> says why this browser cannot start it.</summary>
internal sealed record WebRenderer(string Name, string? Unavailable);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WebRuntimeStatus))]
[JsonSerializable(typeof(string))]
internal sealed partial class WebRuntimeStatusJsonContext : JsonSerializerContext;
