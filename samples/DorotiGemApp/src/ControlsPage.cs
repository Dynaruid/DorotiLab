using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;

namespace DorotiGemApp;

internal static class Tone
{
    public const uint Oak = 0xffcea16e, DeskInk = 0xff21150e;
    public const uint Ink = 0xff34231c, Red = 0xff893821, Quiet = 0xff604938, Faint = 0xff968571, Hair = 0x55745032;
    public static Doroti.Framework.Painting.TextStyle Caps(uint color, double size = 10.5) =>
        Type.Face(size, color, bold: true, spacing: size * .24, height: 1.3);
}

internal sealed class ControlsPage(Stone s, GraphicsFeatureSupport? gpu, FocusNode first, bool expanded,
    Action expand, Action refresh) : StatelessWidget
{
    private static Widget Label(string text, uint color = Tone.Red, bool italic = false, double size = 15.5) =>
        new Text(text, style: Type.Face(size, color, italic: italic, height: 1.4));

    private static Widget Rule() => new SizedBox(height: 1, child: new ColoredBox(color: new Color(Tone.Hair)));

    private static Widget Heading(string text, bool enabled = true) => new Padding(padding: EdgeInsets.CreateOnly(top: 10),
        child: new Text(text.ToUpperInvariant(), style: Tone.Caps(enabled ? Tone.Quiet : Tone.Faint)));

    private static Widget ActionButton(Widget child, Action? action, FocusNode? focus = null) =>
        new TextButton(onPressed: action, focusNode: focus, style: TextButton.styleFrom(
            foregroundColor: new Color(Tone.Red), minimumSize: new Size(44, 44), padding: EdgeInsets.CreateSymmetric(horizontal: 2),
            tapTargetSize: MaterialTapTargetSize.shrinkWrap), child: child);

    // The chosen word carries a hairline beneath it.
    private static Widget Word(string title, bool selected, bool enabled = true)
    {
        uint color = !enabled ? Tone.Faint : selected ? Tone.Red : Tone.Quiet;
        return new Column(mainAxisSize: MainAxisSize.min, children:
        [
            Label(title, color),
            new SizedBox(height: 3),
            new SizedBox(width: 18, height: 1, child: new ColoredBox(color: new Color(selected ? color : 0x00000000)))
        ]);
    }

    private Widget Options<T>(string name, IEnumerable<(string Label, T Value)> options, T current, Action<T> set,
        FocusNode? focus = null, bool enabled = true)
    {
        var choices = options.Select((o, i) =>
        {
            bool on = EqualityComparer<T>.Default.Equals(o.Value, current);
            return (Widget)new Semantics(selected: on, enabled: enabled, child: ActionButton(Word(o.Label, on, enabled),
                enabled ? () => { set(o.Value); refresh(); } : null, i == 0 ? focus : null));
        }).ToList();
        return new Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children:
        [
            Heading(name, enabled),
            new Wrap(alignment: WrapAlignment.spaceBetween, spacing: 6, children: choices),
            new SizedBox(height: 6)
        ]);
    }

    private Widget Choice<T>(string name, T current, Action<T> set, FocusNode? focus = null) where T : struct, Enum =>
        Options(name, Enum.GetValues<T>().Select(value => (value.ToString(), value)), current, set, focus);

    private Widget Toggle(string name, bool current, Action<bool> set, bool enabled) =>
        Options(name, [("Off", false), ("On", true)], current, set, enabled: enabled);

    private static IEnumerable<(string, int)> Counts(int[] values) => values.Select(n => (n.ToString(), n));

    private Widget Level(string label, double value, Action<double> set, bool enabled, bool compact)
    {
        var heading = new Text(label.ToUpperInvariant(), style: Tone.Caps(enabled ? Tone.Quiet : Tone.Faint));
        var slider = new SizedBox(height: 44, child: new Semantics(label: label, child: new SliderTheme(
            data: new SliderThemeData(trackHeight: 1.5, activeTrackColor: new Color(Tone.Red),
                inactiveTrackColor: new Color(0x60745032), disabledActiveTrackColor: new Color(0x60745032),
                disabledInactiveTrackColor: new Color(0x30745032), thumbColor: new Color(Tone.Red),
                disabledThumbColor: new Color(Tone.Faint), overlayColor: new Color(0x18893821),
                thumbShape: new RoundSliderThumbShape(enabledThumbRadius: 5.5, disabledThumbRadius: 4, elevation: 0,
                    pressedElevation: 0)),
            child: new Slider(value: value, onChanged: enabled ? x => { set(x); refresh(); } : null,
                padding: EdgeInsets.CreateSymmetric(horizontal: 8, vertical: 12)))));
        return compact
            ? new Column(crossAxisAlignment: CrossAxisAlignment.stretch, mainAxisSize: MainAxisSize.min, children: [heading, slider])
            : new Row(children: [new SizedBox(width: 104, child: heading), new Expanded(child: slider)]);
    }

    public override Widget build(BuildContext context)
    {
        bool supported = gpu?.Wgsl == true;
        double dpr = MediaQuery.devicePixelRatioOf(context);
        var fidelity = s.Fidelity(dpr);
        void Tune(Func<Fidelity, Fidelity> change) => s.Tune(dpr, change);
        double width = s.View.Wide ? s.View.Leaf : s.View.W;
        bool compact = width < 300 || MediaQuery.textScalerOf(context).scale(15) > 17;
        List<Widget> items =
        [
            new Text("Controls", textAlign: TextAlign.center,
                style: Type.Face(Math.Clamp(width * .082, 23, 33), Tone.Ink, italic: true)),
            Choice("Stone", s.Mineral, x => s.Mineral = x, first), Rule(),
            Choice("Form", s.Cut, x => s.Cut = x), Rule(), new SizedBox(height: 12),
            Level("Refraction", s.Refraction, x => s.Refraction = x, supported, compact),
            Level("Dispersion", s.Dispersion, x => s.Dispersion = x, supported && fidelity.ColourSplit, compact),
            Level("Light", s.Light, x => s.Light = x, true, compact),
            new Wrap(spacing: 22, children:
            [
                ActionButton(Label("Reset stone", Tone.Red, true), () => { s.Reset(); refresh(); }),
                ActionButton(Label("Center stone", Tone.Red, true), () => { s.Centre(); refresh(); })
            ]),
            new SizedBox(height: 6), Rule(),
            new Align(alignment: Alignment.centerLeft, child: ActionButton(new Row(mainAxisSize: MainAxisSize.min, children:
            [
                new Text("RENDERING", style: Tone.Caps(Tone.Quiet)), new SizedBox(width: 10),
                Label(expanded ? "−" : "+", Tone.Quiet)
            ]), expand))
        ];
        if (expanded)
        {
            items.Add(Choice("Quality", s.Quality, x =>
            {
                // Custom starts from whatever was in use.
                if (x == Quality.Custom) Tune(f => f);
                else s.Quality = x;
            }));
            items.Add(Options("Rays per pixel", Counts(Fidelity.SampleChoices), fidelity.Samples,
                n => Tune(f => f with { Samples = n }), enabled: supported));
            items.Add(Options("Bounces", Counts(Fidelity.BounceChoices), fidelity.Bounces,
                n => Tune(f => f with { Bounces = n }), enabled: supported));
            items.Add(Toggle("Caustics", fidelity.Caustics, x => Tune(f => f with { Caustics = x }), supported));
            items.Add(Toggle("Soft shadow", fidelity.SoftShadow, x => Tune(f => f with { SoftShadow = x }), supported));
            items.Add(Toggle("Colour split", fidelity.ColourSplit, x => Tune(f => f with { ColourSplit = x }), supported));
            items.Add(Rule());
            items.Add(Options("Page curve steps", Counts(Fidelity.StepChoices), fidelity.PageSteps,
                n => Tune(f => f with { PageSteps = n }), enabled: supported));
            items.Add(Options("Page resolution", Fidelity.ScaleChoices.Select(x => (x.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\u00d7", x)), fidelity.PageScale,
                x => Tune(f => f with { PageScale = x }), enabled: supported));
            items.Add(Rule());
            items.Add(new SizedBox(height: 10));
            items.Add(Label(gpu?.Backend ?? "Renderer pending", Tone.Ink, size: 14));
            items.Add(new SizedBox(height: 4));
            items.Add(Label(supported ? "WGSL supported" :
                $"WGSL unavailable. {gpu?.Reason ?? "No GPU effect backend."} Refraction, dispersion and ink filtering are off.",
                Tone.Quiet, true, 14));
        }
        else items.Add(Label("Drag the stone. Turn it by the rim or wheel.\nPull a page or tap a corner to turn it.\n" +
            "Arrows move. Shift speeds up. [ ] rotate.\nHome resets. Page Up and Down turn pages.", Tone.Quiet, true, 14));
        return new SingleChildScrollView(primary: false, child: new Column(mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch, children: items));
    }
}
