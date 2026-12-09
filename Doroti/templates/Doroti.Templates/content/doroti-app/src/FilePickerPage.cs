using Doroti.Framework.Widgets;
using Doroti.Plugins;
using Doroti.Ui;
using M = Doroti.Material;

namespace DorotiTemplateApp;

internal sealed class FilePickerPage : StatefulWidget
{
    public override IState createState() => new FilePickerState();
}

internal sealed class FilePickerState : State<FilePickerPage>
{
    private static readonly FilePickOptions Options = new(AllowMultiple: true);
    private readonly CancellationTokenSource _lifetime = new();
    private bool _busy;
    private string _status = "";

    private async void Choose()
    {
        if (_busy) return;
        setState(() => _busy = true);
        string message;
        try
        {
            var token = _lifetime.Token;
            var client = NativeFeatures.ForView(View.of(context));
            var available = await client.GetCapabilitiesAsync(token);
            if (!available.FilePicker) message = "File selection is unsupported on this target.";
            else
            {
                await using var result = await client.PickFilesAsync(Options, token);
                message = result.Status switch
                {
                    FilePickStatus.selected => string.Join("\n", result.Files.Select(file => $"{file.Name} ({file.Length} bytes)")),
                    FilePickStatus.cancelled => "Selection cancelled.",
                    FilePickStatus.denied => "Access denied.",
                    FilePickStatus.unsupported => "File selection is unsupported on this target.",
                    _ => result.Message ?? "File selection failed."
                };
            }
        }
        catch (OperationCanceledException) { message = "Selection cancelled."; }
        catch (Exception error) { message = error.Message; }
        if (mounted) setState(() => { _status = message; _busy = false; });
    }

    public override Widget build(BuildContext context) => new M.Scaffold(body: new SafeArea(
        child: new Column(children: [
            new FilePickerActivation(options: Options, child: new M.FilledButton(
                onPressed: _busy ? null : Choose, child: new Text("Choose files"))),
            new Text(_status)
        ])));

    public override void dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
        base.dispose();
    }
}
