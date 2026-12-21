using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;
using static DorotiGemApp.Parts;

namespace DorotiGemApp;

internal sealed class ControlsPage(Stone s, GraphicsFeatureSupport? gpu, FocusNode first, Action graphics,
    Action refresh) : StatelessWidget
{
    private Widget Choice<T>(string name, T current, Action<T> set, FocusNode? focus = null) where T : struct, Enum =>
        Options(name, Enum.GetValues<T>().Select(value => (value.ToString(), value)), current, set, refresh, focus);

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
        double dpr = MediaQuery.devicePixelRatioOf(context);
        var fidelity = s.Fidelity(dpr);
        // Refraction and dispersion only exist in the traced stone.
        bool traced = gpu?.Wgsl == true && fidelity.Traced;
        double width = s.View.Wide ? s.View.Leaf : s.View.W;
        bool compact = width < 300 || MediaQuery.textScalerOf(context).scale(15) > 17;
        List<Widget> items =
        [
            new Text("Controls", textAlign: TextAlign.center,
                style: Type.Face(Math.Clamp(width * .082, 23, 33), Tone.Ink, italic: true)),
            Choice("Stone", s.Mineral, x => s.Mineral = x, first), Rule(),
            Choice("Form", s.Cut, x => s.Cut = x), Rule(), new SizedBox(height: 12),
            Level("Refraction", s.Refraction, x => s.Refraction = x, traced, compact),
            Level("Dispersion", s.Dispersion, x => s.Dispersion = x, traced && fidelity.ColourSplit, compact),
            Level("Light", s.Light, x => s.Light = x, true, compact),
            new Wrap(spacing: 22, children:
            [
                ActionButton(Label("Reset stone", Tone.Red, true), () => { s.Reset(); refresh(); }),
                ActionButton(Label("Center stone", Tone.Red, true), () => { s.Centre(); refresh(); })
            ]),
            new SizedBox(height: 6), Rule(),
            new Align(alignment: Alignment.centerLeft, child: ActionButton(new Row(mainAxisSize: MainAxisSize.min, children:
            [
                new Text("GRAPHICS", style: Tone.Caps(Tone.Quiet)), new SizedBox(width: 12),
                Label($"{s.Quality} \u2192", Tone.Red, true)
            ]), graphics)),
            Label("Drag the stone. Turn it by the rim or wheel.\nPull a page or tap a corner to turn it.\n" +
                "Arrows move. Shift speeds up. [ ] rotate.\nHome resets. Page Up and Down turn pages.", Tone.Quiet, true, 14)
        ];
        return new SingleChildScrollView(primary: false, child: new Column(mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch, children: items));
    }
}
