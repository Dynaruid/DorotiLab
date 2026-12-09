using System.Text;
using Doroti.Framework.Foundation;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Semantics;
using Doroti.Framework.Widgets;
using Doroti.Ui;
using M = Doroti.Material;

namespace MaterialSample;

/// <summary>Shared IME, focus and native-view lifetime scene. Launch with DOROTI_SAMPLE=input.</summary>
internal sealed class InputLifetimeSample : StatefulWidget
{
    public override IState createState() => new InputLifetimeState();
}

internal sealed class InputLifetimeState : State<InputLifetimeSample>
{
    private readonly TextEditingController _first = new();
    private readonly TextEditingController _last = new("한글 재변환 · مرحبا 123 · 👩‍💻");
    private readonly GlobalKey<IState> _multilingual = new();
    private string _geometry = "";

    private void SelectExample(string text)
    {
        var start = _last.text.IndexOf(text, StringComparison.Ordinal);
        if (start < 0) return;
        _last.selection = new TextSelection(baseOffset: start, extentOffset: start + text.Length);
        Doroti.Framework.Scheduler.SchedulerBinding.instance.addPostFrameCallback(_ =>
        {
            if (mounted) InspectSelection();
        });
    }

    private void InspectSelection()
    {
        RenderEditable? editor = null;
        void Find(RenderObject node)
        {
            if (node is RenderEditable editable) editor = editable;
            else if (editor is null) node.visitChildren(Find);
        }
        if (_multilingual.currentContext?.findRenderObject() is { } root) Find(root);
        if (editor is null || !_last.selection.isValid) return;
        var selection = _last.selection;
        var semantics = new SemanticsConfiguration();
        editor.describeSemanticsConfiguration(semantics);
        var boxes = editor.getBoxesForSelection(selection);
        var caret = editor.getLocalRectForCaret(selection.extent);
        var spoken = semantics.textSelection;
        var runs = semantics.hostTextGeometry?.Runs.Where(run =>
            run.End > selection.start && run.Start < selection.end).Select(run => $"{run.Start}–{run.End}");
        static string Bounds(double l, double t, double r, double b) => $"[{l:F1},{t:F1},{r:F1},{b:F1}]";
        var paint = boxes.Select(box => Bounds(box.left, box.top, box.right, box.bottom));
        setState(() => _geometry = $"UTF-16 {selection.baseOffset}→{selection.extentOffset}, " +
            $"caret {Bounds(caret.left, caret.top, caret.right, caret.bottom)}, " +
            $"paint {string.Join(", ", paint)}, semantics {spoken?.baseOffset}→{spoken?.extentOffset}, " +
            $"runs {string.Join(", ", runs ?? [])}");
    }
    private int _generation;
    private bool _visible = true;
    private bool _showWeb;
    private string _status = "Native views preparing";
    private readonly PlatformViewDescriptor _editor = new("doroti/native-editor", Encoding.UTF8.GetBytes("{\"text\":\"Native editor\"}"));
    private readonly PlatformViewDescriptor _web = new("doroti/webview", Encoding.UTF8.GetBytes("<meta charset='utf-8'><label>Web input <input aria-label='Web input'></label>"));

    private void Report(string message)
    {
        if (mounted) setState(() => _status = message);
    }
    private void Created(PlatformViewHandle handle)
    {
        Report(_showWeb ? "WebView ready" : "Native editor ready");
    }
    public override Widget build(BuildContext context)
    {
        var owner = View.of(context);
        return new M.Scaffold(
            appBar: new PreferredSize(preferredSize: Size.fromHeight(56),
                child: new ClipRect(child: new M.AppBar(title: new Text("Input and native view lifetime")))),
            body: new SingleChildScrollView(child: new Padding(padding: Doroti.Framework.Painting.EdgeInsets.CreateAll(16), child:
                new Column(crossAxisAlignment: CrossAxisAlignment.stretch, children:
                [
                    new Text("Compose Korean, move with Tab / Shift+Tab, then recreate native views."),
                    new M.TextField(controller: _first, maxLines: 3,
                        decoration: new M.InputDecoration(labelText: "Framework input before native views")),
                    new ValueListenableBuilder<TextEditingValue>(valueListenable: _first,
                        builder: (_, value, _) => new Text($"Selection {value.selection.start}:{value.selection.end} · composing {value.composing.start}:{value.composing.end}")),
                    new Wrap(children:
                    [
                        new M.TextButton(onPressed: () => setState(() => _visible = !_visible), child: new Text(_visible ? "Remove native views" : "Create native views")),
                        new M.TextButton(onPressed: () => setState(() => _generation++), child: new Text("Recreate native views")),
                        new M.TextButton(onPressed: () => setState(() => { _showWeb = !_showWeb; _generation++; }), child: new Text(_showWeb ? "Use native editor" : "Use WebView")),
                    ]),
                    new Text(_status),
                    .. _visible && owner.registeredCapabilityIds.Contains(DorotiCapabilityIds.PlatformViews) ? new Widget[]
                    {
                        new SizedBox(height: _showWeb ? 140 : 80, child: new PlatformView(owner, _showWeb ? _web : _editor,
                            key: new ValueKey<string>($"native-{_generation}"), onCreated: Created, onError: e => Report(e.Message))),
                    } : [],
                    new ClipRect(child: new M.TextField(key: _multilingual, controller: _last, maxLines: 3,
                        decoration: new M.InputDecoration(labelText: "Framework input after native views"))),
                    new Wrap(children:
                    [
                        new M.TextButton(onPressed: () => SelectExample("한글"), child: new Text("Select 한글")),
                        new M.TextButton(onPressed: () => SelectExample("مرحبا 123"), child: new Text("Select مرحبا 123")),
                        new M.TextButton(onPressed: () => SelectExample("👩‍💻"), child: new Text("Select 👩‍💻")),
                        new M.TextButton(onPressed: InspectSelection, child: new Text("Inspect selection")),
                    ]),
                    new Text(_geometry),
                ]))));
    }
    public override void dispose()
    {
        _first.dispose(); _last.dispose();
        base.dispose();
    }
}
