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

// The pieces the controls are set in: words to choose between, headings in small capitals and hairlines.
internal static class Parts
{
    public static Widget Label(string text, uint color = Tone.Red, bool italic = false, double size = 15.5) =>
        new Text(text, style: Type.Face(size, color, italic: italic, height: 1.4));

    public static Widget Rule() => new SizedBox(height: 1, child: new ColoredBox(color: new Color(Tone.Hair)));

    public static Widget Heading(string text, bool enabled = true) => new Padding(padding: EdgeInsets.CreateOnly(top: 10),
        child: new Text(text.ToUpperInvariant(), style: Tone.Caps(enabled ? Tone.Quiet : Tone.Faint)));

    public static Widget ActionButton(Widget child, Action? action, FocusNode? focus = null) =>
        new TextButton(onPressed: action, focusNode: focus, style: TextButton.styleFrom(
            foregroundColor: new Color(Tone.Red), minimumSize: new Size(44, 44), padding: EdgeInsets.CreateSymmetric(horizontal: 2),
            tapTargetSize: MaterialTapTargetSize.shrinkWrap), child: child);

    // The chosen word carries a hairline beneath it.
    private static Widget Word(string title, bool selected, bool enabled)
    {
        uint color = !enabled ? Tone.Faint : selected ? Tone.Red : Tone.Quiet;
        return new Column(mainAxisSize: MainAxisSize.min, children:
        [
            Label(title, color),
            new SizedBox(height: 3),
            new SizedBox(width: 18, height: 1, child: new ColoredBox(color: new Color(selected ? color : 0x00000000)))
        ]);
    }

    // Spread lays the words across the whole width; otherwise they stand together from the start.
    public static Widget Options<T>(string name, IEnumerable<(string Label, T Value)> options, T current, Action<T> set,
        Action after, FocusNode? focus = null, bool enabled = true, bool spread = true)
    {
        var choices = options.Select((o, i) =>
        {
            bool on = EqualityComparer<T>.Default.Equals(o.Value, current);
            return (Widget)new Semantics(selected: on, enabled: enabled, child: ActionButton(Word(o.Label, on, enabled),
                enabled ? () => { set(o.Value); after(); } : null, i == 0 ? focus : null));
        }).ToList();
        return new Column(mainAxisSize: MainAxisSize.min, crossAxisAlignment: CrossAxisAlignment.stretch, children:
        [
            Heading(name, enabled),
            new Wrap(alignment: spread ? WrapAlignment.spaceBetween : WrapAlignment.start, spacing: 6,
                children: choices),
            new SizedBox(height: 6)
        ]);
    }

    public static Widget Toggle(string name, bool current, Action<bool> set, Action after, bool enabled = true,
        bool spread = true) => Options(name, [("Off", false), ("On", true)], current, set, after, enabled: enabled, spread: spread);

    public static IEnumerable<(string, int)> Counts(int[] values, string? none = null) =>
        values.Select(n => (n == 0 && none != null ? none : n.ToString(), n));
}
