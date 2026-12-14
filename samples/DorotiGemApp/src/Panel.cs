using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;

namespace DorotiGemApp;

internal static class Tone
{
    // Pale gilt for what is chosen, its shadow for what is not.
    public const uint Gilt = 0xffecd9b0, Quiet = 0xff9c8c72, Faint = 0xff6d6152, Hair = 0x38d8c4a0, Night = 0xfb0f0b09;
    public static Doroti.Framework.Painting.TextStyle Caps(uint color, double size = 10.5) =>
        Type.Face(size, color, bold: true, spacing: size * .24, height: 1.3);
}

internal sealed class Panel(Stone s, GraphicsFeatureSupport? gpu, FocusNode first, bool expanded,
    Action expand, Action refresh) : StatelessWidget
{
    private static Widget Label(string text, uint color = Tone.Gilt, bool italic = false, double size = 15.5) =>
        new Text(text, style: Type.Face(size, color, italic: italic, height: 1.4));

    private static Widget Rule() => new SizedBox(height: 1, child: new ColoredBox(color: new Color(Tone.Hair)));

    private static Widget Heading(string text) => new Padding(padding: EdgeInsets.CreateOnly(top: 18, bottom: 2),
        child: new Text(text.ToUpperInvariant(), style: Tone.Caps(Tone.Quiet)));

    private static Widget ActionButton(Widget child, Action action, FocusNode? focus = null) =>
        new TextButton(onPressed: action, focusNode: focus, style: TextButton.styleFrom(
            foregroundColor: new Color(Tone.Gilt), minimumSize: new Size(44, 44), padding: EdgeInsets.CreateSymmetric(horizontal: 2),
            tapTargetSize: MaterialTapTargetSize.shrinkWrap), child: child);

    // The chosen word carries a hairline beneath it.
    private static Widget Word(string title, bool selected) => new Column(mainAxisSize: MainAxisSize.min, children:
    [
        Label(title, selected ? Tone.Gilt : Tone.Quiet),
        new SizedBox(height: 3),
        new SizedBox(width: 18, height: 1, child: new ColoredBox(color: new Color(selected ? Tone.Gilt : 0x00000000)))
    ]);

    private Widget Choice<T>(string name, T current, Action<T> set, bool compact, FocusNode? focus = null) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var choices = values.Select((value, i) => (Widget)new Semantics(selected: value.Equals(current),
            child: ActionButton(Word(value.ToString(), value.Equals(current)), () => { set(value); refresh(); },
                i == 0 ? focus : null))).ToList();
        return new Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children:
        [
            Heading(name),
            compact ? new Wrap(spacing: 14, children: choices)
                : new Row(mainAxisAlignment: MainAxisAlignment.spaceBetween, children: choices),
            new SizedBox(height: 6)
        ]);
    }

    private Widget Level(string label, double value, Action<double> set, bool enabled, bool compact)
    {
        var heading = new Text(label.ToUpperInvariant(), style: Tone.Caps(enabled ? Tone.Quiet : Tone.Faint));
        var slider = new SizedBox(height: 44, child: new Semantics(label: label, child: new SliderTheme(
            data: new SliderThemeData(trackHeight: 1.5, activeTrackColor: new Color(Tone.Gilt),
                inactiveTrackColor: new Color(0x40d8c4a0), disabledActiveTrackColor: new Color(0x40d8c4a0),
                disabledInactiveTrackColor: new Color(0x20d8c4a0), thumbColor: new Color(Tone.Gilt),
                disabledThumbColor: new Color(Tone.Faint), overlayColor: new Color(0x18ecd9b0),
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
        bool compact = (s.View.Wide ? s.View.Panel : s.View.Width) < 300 || MediaQuery.textScalerOf(context).scale(15) > 17;
        List<Widget> items =
        [
            Choice("Stone", s.Mineral, x => s.Mineral = x, compact, first), Rule(),
            Choice("Cut", s.Cut, x => s.Cut = x, compact), Rule(), new SizedBox(height: 12),
            Level("Refraction", s.Refraction, x => s.Refraction = x, supported, compact),
            Level("Dispersion", s.Dispersion, x => s.Dispersion = x, supported, compact),
            Level("Light", s.Light, x => s.Light = x, true, compact),
            new Align(alignment: Alignment.centerLeft, child: ActionButton(Label("Reset stone", Tone.Gilt, true),
                () => { s.Reset(); s.Reveal(); refresh(); })),
            new SizedBox(height: 6), Rule(),
            new Align(alignment: Alignment.centerLeft, child: ActionButton(new Row(mainAxisSize: MainAxisSize.min, children:
            [
                new Text("RENDERING", style: Tone.Caps(Tone.Quiet)), new SizedBox(width: 10),
                Label(expanded ? "−" : "+", Tone.Quiet)
            ]), expand))
        ];
        if (expanded)
        {
            items.Add(Choice("Quality", s.Quality, x => s.Quality = x, compact));
            items.Add(Label(gpu?.Backend ?? "Renderer pending", Tone.Gilt, size: 14));
            items.Add(new SizedBox(height: 4));
            items.Add(Label(supported ? "WGSL supported" :
                $"WGSL unavailable. {gpu?.Reason ?? "No GPU effect backend."} Refraction, dispersion and ink filtering are off.",
                Tone.Quiet, true, 14));
        }
        else items.Add(Label("Drag to move.\nTurn by the rim or wheel.\nPull a page or tap a corner.\n\nArrows move. Shift speeds up.\n[ ] rotate. Home resets.\nPage Up and Down turn pages.",
            Tone.Quiet, true, 14));
        bool wide = s.View.Wide;
        Widget hair = new ColoredBox(color: new Color(Tone.Hair));
        Widget sheet = new ColoredBox(color: new Color(Tone.Night), child: new Padding(
            padding: EdgeInsets.CreateOnly(top: wide ? 52 : 6, left: 26, right: 24, bottom: 12),
            child: new SingleChildScrollView(primary: false, child: new Column(mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.stretch, children: items))));
        return wide
            ? new Row(crossAxisAlignment: CrossAxisAlignment.stretch, children:
                [new SizedBox(width: 1, child: hair), new Expanded(child: sheet)])
            : new Column(crossAxisAlignment: CrossAxisAlignment.stretch, children:
                [new SizedBox(height: 1, child: hair), new Expanded(child: sheet)]);
    }
}
