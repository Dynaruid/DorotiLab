using System.Globalization;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;
using static DorotiGemApp.Parts;

namespace DorotiGemApp;

// Every setting the two effects spend time on, apart from the stone itself.
// It stands to one side with a light veil, so the stone shows each change at once.
internal sealed class GraphicsDialog(Stone s, GraphicsFeatureSupport? gpu, Action refresh) : StatefulWidget
{
    private readonly Stone stone = s;
    private readonly GraphicsFeatureSupport? features = gpu;
    private readonly Action changed = refresh;
    public const double Width = 600;

    public static void Show(BuildContext context, Stone s, GraphicsFeatureSupport? gpu, Action refresh) =>
        Doroti.Material.DialogLibrary.showDialog<object>(context, _ => new GraphicsDialog(s, gpu, refresh),
            barrierColor: new Color(0x26140c06), barrierLabel: "Close graphics settings",
            presentation: WindowPresentation.Overlay);

    public override IState createState() => new Panel();

    private sealed class Panel : State<GraphicsDialog>
    {
        private void Changed()
        {
            widget.changed();
            if (mounted) setState(() => { });
        }

        private static Widget Section(string title) => new Padding(padding: EdgeInsets.CreateOnly(top: 6),
            child: new Text(title, style: Type.Face(19, Tone.Ink, italic: true)));

        private static Widget Pile(List<Widget> children) => new Column(mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch, children: children);

        public override Widget build(BuildContext context)
        {
            var s = widget.stone;
            var gpu = widget.features;
            double dpr = MediaQuery.devicePixelRatioOf(context);
            var f = s.Fidelity(dpr);
            void Tune(Func<Fidelity, Fidelity> change) => s.Tune(dpr, change);
            bool supported = gpu?.Wgsl == true;
            bool traced = supported && f.Traced, curved = supported && f.Curved;

            Widget Ints(string name, int[] values, int current, Func<Fidelity, int, Fidelity> set, bool enabled,
                string? none = null) =>
                Options(name, Counts(values, none), current, n => Tune(x => set(x, n)), Changed, enabled: enabled, spread: false);

            var stone = Pile(
            [
                Section("Stone"),
                Toggle("Ray-traced stone", f.Traced, x => Tune(v => v with { Traced = x }), Changed, supported, false),
                Ints("Rays per pixel", Fidelity.SampleChoices, f.Samples, (v, n) => v with { Samples = n }, traced),
                Ints("Bounces inside", Fidelity.BounceChoices, f.Bounces, (v, n) => v with { Bounces = n }, traced),
                Toggle("Colour split", f.ColourSplit, x => Tune(v => v with { ColourSplit = x }), Changed, traced, false)
            ]);
            var light = Pile(
            [
                Section("Light"),
                Toggle("Studio light", f.Studio, x => Tune(v => v with { Studio = x }), Changed, spread: false),
                Toggle("Window shadows", f.Window, x => Tune(v => v with { Window = x }), Changed, spread: false),
                Ints("Soft shadow rays", Fidelity.ShadowChoices, f.ShadowRays, (v, n) => v with { ShadowRays = n }, traced, "Off"),
                Ints("Caustic rays", Fidelity.CausticChoices, f.Caustics, (v, n) => v with { Caustics = n }, traced, "Off")
            ]);
            var pages = Pile(
            [
                Section("Pages"),
                Toggle("Curved pages", f.Curved, x => Tune(v => v with { Curved = x }), Changed, supported, false),
                Ints("Curve steps", Fidelity.StepChoices, f.PageSteps, (v, n) => v with { PageSteps = n }, curved),
                Options("Page resolution", Fidelity.ScaleChoices.Select(x => (x.ToString(CultureInfo.InvariantCulture) + "\u00d7", x)),
                    f.PageScale, x => Tune(v => v with { PageScale = x }), Changed, enabled: curved, spread: false)
            ]);

            string status = supported
                ? $"{gpu!.Backend} \u00b7 WGSL supported. Higher settings cost more of every frame."
                : $"{gpu?.Backend ?? "Renderer pending"} \u00b7 WGSL unavailable. {gpu?.Reason ?? "No GPU effect backend."} " +
                  "The stone is drawn flat and the pages lie straight.";
            // The stone's column is as wide as its longest row of choices.
            var body = new LayoutBuilder(builder: (_, box) => box.maxWidth >= 500
                ? new Row(crossAxisAlignment: CrossAxisAlignment.start, children:
                [
                    new SizedBox(width: 300, child: stone), new SizedBox(width: 24),
                    new Expanded(child: Pile([light, new SizedBox(height: 6), pages]))
                ])
                : Pile([stone, light, pages]));

            var sheet = Pile(
            [
                new Row(crossAxisAlignment: CrossAxisAlignment.center, children:
                [
                    new Expanded(child: new Semantics(header: true, child: new Text("Graphics",
                        style: Type.Face(30, Tone.Ink, italic: true)))),
                    ActionButton(Label("Done", Tone.Red, true), () => Navigator.of(context).pop<object>())
                ]),
                Options("Preset", Enum.GetValues<Quality>().Select(q => (q.ToString(), q)), s.Quality, q =>
                {
                    // Custom starts from whatever was in use.
                    if (q == Quality.Custom) Tune(x => x);
                    else s.Quality = q;
                }, Changed),
                Rule(),
                body,
                new SizedBox(height: 8), Rule(), new SizedBox(height: 10),
                Label(status, Tone.Quiet, true, 13.5)
            ]);

            // On a broad window the sheet keeps clear of the stone on the left leaf.
            var size = MediaQuery.sizeOf(context);
            return new Dialog(backgroundColor: new Color(Illustration.Stock), surfaceTintColor: new Color(0x00000000),
                elevation: 18, shadowColor: new Color(0xff2a1a10),
                shape: new RoundedRectangleBorder(borderRadius: BorderRadius.CreateCircular(4)),
                alignment: size.width >= Width * 1.6 ? Alignment.centerRight : Alignment.center,
                insetPadding: EdgeInsets.CreateSymmetric(horizontal: 20, vertical: 20),
                constraints: new BoxConstraints(maxWidth: Width),
                child: new SingleChildScrollView(padding: EdgeInsets.CreateFromLTRB(28, 18, 22, 20), child: sheet));
        }
    }
}
