using Doroti.Framework.Painting;
using Doroti.Generated;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Ui;
using static System.Math;

namespace DorotiGemApp;

internal static class Type
{
    public static Doroti.Framework.Painting.TextStyle Face(double size, uint color, bool italic = false, bool bold = false,
        double height = 1.2, double spacing = 0, double words = 0) => new(fontFamily: "Source Serif 4", fontSize: size,
            color: new Color(color), fontStyle: italic ? FontStyle.italic : FontStyle.normal,
            fontWeight: bold ? FontWeight.w600 : FontWeight.w400, height: height, letterSpacing: spacing,
            wordSpacing: words);
}

// Static leaves and the desk keep their widgets while only the stone moves.
internal sealed class Book(Stone stone, TextEditingController note, FocusNode editor, bool curved, double dpr,
    Widget? controls) : StatelessWidget
{
    private record Entry(string Title, string Story, string Coda, string Red, string Blue);

    private static readonly Entry[] Pages =
    [
        new("Rock crystal", "On the last day of frost I found a piece of winter that would not melt. I put it in my pocket and walked all the way home with my hand around it.",
            "By the fire it took the warmth of my palm. The little fractures inside it kept the shape of snow.", "winter light", "clear water"),
        new("A second line", "I laid the crystal on an open book. A word came loose from its line and lodged in the next. Under the long edges of the stone, every letter had acquired a twin.",
            "I turned it by one corner. The two lines crossed, then fell into place like the teeth of a key.", "hold it still", "turn slowly"),
        new("The ruby", "At the cutter’s bench a red stone lay in a saucer of milk. The white beneath it let its colour run all the way to the rim.",
            "He lifted it with the tip of a feather. The dark heart of the stone went with it. The saucer held no stain.", "red thread", "silk inside"),
        new("Two hands", "My sister wrote in blue. I answered in red, in the very same space. By supper we had made a small knot of our two hands.",
            "Through the ruby I could read her half of the letter. I had promised to keep it, and I have.", "dear sister", "come home"),
        new("Sapphire", "The sea was grey that morning. Only the sapphire in the brass ring on the sill kept a little of yesterday’s blue.",
            "I took the ring down to the harbour. A thin white sail moved across its face as I walked.", "due north", "safe return"),
        new("Last light", "When the lamps came on I closed the shutters. Between the boards a single thread of light reached the open book.",
            "I left the stone there to mark the place. In the morning I found the light a little farther down the page.", "at sunrise", "one more leaf")
    ];

    private sealed record Setting(string[] Lines, double[] Gaps);

    // The dropped capital narrows the first lines. Justify each row in its own measure.
    private static Setting Compose(Entry entry, double width, double indent, int lines)
    {
        var face = Type.Face(Body, Ink, height: Leading);
        double Measure(string text) => TextPainter.computeWidth(new TextSpan(text: text, style: face), TextDirection.ltr);
        double space = Measure("a a") - Measure("aa");
        var rows = new List<List<string>>();
        var line = new List<string>();
        double used = 0;
        bool full = false;
        double Room(int row) => width - (row < CapLines ? indent : 0);
        var words = (entry.Story + " " + entry.Coda).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // The initial is set apart as a dropped capital.
        words[0] = words[0][1..];
        foreach (var word in words)
        {
            if (word.Length == 0) continue;
            double wide = Measure(word);
            if (line.Count != 0 && used + space + wide > Room(rows.Count))
            {
                rows.Add(line);
                line = [];
                used = 0;
                if (rows.Count >= lines) { full = true; break; }
            }
            used += (line.Count == 0 ? 0 : space) + wide;
            line.Add(word);
        }
        if (line.Count != 0) rows.Add(line);
        // A page that runs out of room ends on its last whole sentence. When
        // not even the first sentence fits, it breaks off with an ellipsis.
        var filled = rows.Select(row => row.ToList()).ToList();
        while (full && rows.Count > 0 && !rows[^1][^1].EndsWith('.'))
        {
            rows[^1].RemoveAt(rows[^1].Count - 1);
            if (rows[^1].Count == 0) rows.RemoveAt(rows.Count - 1);
        }
        if (full && rows.Count == 0 && filled.Count > 0)
        {
            rows = filled;
            rows[^1][^1] += "\u2026";
        }
        var gaps = new double[rows.Count];
        for (int i = 0; i < rows.Count - 1; i++)
        {
            double slack = Room(i) - Measure(string.Join(" ", rows[i]));
            double gap = rows[i].Count > 1 ? slack / (rows[i].Count - 1) : 0;
            // A line too loose to stretch is left ragged.
            gaps[i] = gap > space * 1.4 ? 0 : Max(0, gap);
        }
        return new([.. rows.Select(row => string.Join(" ", row))], gaps);
    }

    private const double Body = 17.5, Leading = 1.5;
    private const uint Ink = 0xff2b201a;
    private const int CapLines = 2;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        (int Index, double Width, double Indent, int Lines), Setting> typeset = new();

    public override Widget build(BuildContext context)
    {
        var v = stone.View;
        var textScale = MediaQuery.textScalerOf(context).scale(17.5)/17.5;
        // One studio lights the wood, the book and the stone.
        var fidelity = stone.Fidelity(dpr);
        bool studio = fidelity.Studio;
        var children = new List<Widget>
        {
            Tabletop.Wood(v, studio),
            new RepaintBoundary(child: new CustomPaint(painter: new Desk(v, stone.Beam, curved, studio, fidelity.Window), isComplex: true))
        };
        double w = v.Wide ? v.Leaf : v.W, h = v.Wide ? v.H : v.Leaf;
        int left = stone.Spread, right = left;
        var turning = new List<(int Side, int Spread, double Progress)>();
        if (stone.Riffling)
        {
            // A settled leaf belongs to the left stack. Every lifted leaf uncovers one on the right.
            for (int spread = stone.Spread; spread < Stone.ControlsSpread; spread++)
            {
                double t = stone.LeafProgress(spread);
                if (t <= 0) break;
                right = spread + 1;
                if (t >= 1) left = right;
                else turning.Add((1, spread, t));
            }
            // The leaf seen edge-on is closest. Draw from the two stacks towards it.
            double edge = v.Wide ? .43 : .29;
            turning.Sort((a, b) => Abs(b.Progress - edge).CompareTo(Abs(a.Progress - edge)));
        }
        else if (stone.Controls) left = right = Stone.ControlsSpread;
        else if (stone.Turning)
        {
            if (stone.Turn > 0) right++;
            else left--;
            turning.Add((stone.Turn, stone.Spread, stone.Progress));
        }
        int Shown(int side) => side < 0 ? left : right;
        int Index(int side, int spread) => spread * 2 + (side > 0 ? 1 : 0);
        Widget Leaf(int side, int spread, double angle, bool moving) =>
            new Positioned(left: 0, top: 0, width: w, height: h,
                child: new Transform(transform: v.LeafTransform(side, angle), child: new ClipRect(
                    clipper: new LeafClip(side, v.Wide, v.Gutter),
                    child: Paper(Index(side, spread), side, w, h, moving ? Sin(angle) : 0, !stone.Turning, textScale, false))));

        if (curved)
        {
            // Draw the pages flat inside the effect and let the shader lay them over the arch.
            var f = stone.Fidelity(dpr);
            double fine = f.PageScale;
            var box = v.Pages;
            var origin = new Offset(Floor(box.left) - 2, Floor(box.top) - 2);
            double wide = Ceiling(Max(box.right + 2 - origin.dx, v.W * fine)), tall = Ceiling(Max(box.bottom + 2 - origin.dy, v.H * fine));
            var leaves = new List<Widget>();
            foreach (var side in new[] { -1, 1 })
            {
                var corner = side < 0 ? Offset.zero : v.Point(v.Leaf, 0);
                Widget flat = new Stack(children:
                [
                    new Positioned(left: corner.dx, top: corner.dy, width: w, height: h,
                        child: Paper(Index(side, Shown(side)), side, w, h, 0, !stone.Turning, textScale, true))
                ]);
                if (fine != 1) flat = Transform.CreateScale(scale: fine, alignment: Alignment.topLeft, child: flat);
                var placed = Matrix4.translationValues(-origin.dx, -origin.dy, 0);
                placed.multiply(v.LeafTransform(side, 0));
                placed.translate(-corner.dx, -corner.dy);
                placed.multiply(Matrix4.diagonal3Values(1 / fine, 1 / fine, 1));
                leaves.Add(new Ghost(placed, flat));
            }
            var low = v.Unproject(0);
            var high = v.Unproject(1);
            double level = Cos(Stone.Elevation);
            var data = new BookParameters
            {
                p_frame_0 = (float)origin.dx, p_frame_1 = (float)origin.dy, p_frame_2 = (float)wide, p_frame_3 = (float)tall,
                p_book_0 = (float)v.W, p_book_1 = (float)v.H, p_book_2 = (float)v.Leaf, p_book_3 = (float)fine,
                p_form_0 = (float)BookView.Swell, p_form_1 = (float)BookView.Valley, p_form_2 = (float)BookView.Roll,
                p_form_3 = v.Wide ? 1 : 0,
                p_lamp_0 = (float)(-stone.Beam.dx * level), p_lamp_1 = (float)(-stone.Beam.dy * level),
                p_lamp_2 = (float)Sin(Stone.Elevation), p_lamp_3 = (float)dpr,
                p_low0_0 = low[0], p_low0_1 = low[1], p_low0_2 = low[2], p_low0_3 = f.PageSteps,
                p_low1_0 = low[3], p_low1_1 = low[4], p_low1_2 = low[5],
                p_low2_0 = low[6], p_low2_1 = low[7], p_low2_2 = low[8],
                p_high0_0 = high[0], p_high0_1 = high[1], p_high0_2 = high[2],
                p_high1_0 = high[3], p_high1_1 = high[4], p_high1_2 = high[5],
                p_high2_0 = high[6], p_high2_1 = high[7], p_high2_2 = high[8],
                p_studio_0 = (float)Cos(Studio.Turn(stone.Beam)), p_studio_1 = (float)Sin(Studio.Turn(stone.Beam)),
                p_studio_3 = studio ? 1 : 0
            };
            // The studio's nine weights close the uniforms.
            var bytes = data.Snapshot().Bytes.ToArray();
            Studio.SkyBytes.CopyTo(bytes, bytes.Length - Studio.SkyBytes.Length);
            children.Add(new Positioned(left: origin.dx, top: origin.dy, width: wide, height: tall,
                child: new GpuEffect(Effects.Book, parameters: new GpuEffectParameters(bytes),
                    child: new Stack(fit: StackFit.expand, children: leaves))));
        }
        else
        {
            foreach (var side in new[] { -1, 1 })
                children.Add(Leaf(side, Shown(side), 0, false));
            children.Add(new IgnorePointer(child: new CustomPaint(painter: new Fold(v, stone.Beam, studio))));
        }
        foreach (var (side, spread, t) in turning)
        {
            if (!curved)
            {
                bool front = t < .5;
                children.Add(new IgnorePointer(child: new CustomPaint(painter:
                    new LeafShadow(v, stone.Beam, side * Cos(PI * t) * v.Leaf, Sin(PI * t)))));
                children.Add(Leaf(front ? side : -side, spread + (front ? 0 : side), PI * (front ? t : 1-t), true));
                continue;
            }
            // The leaf bends with the arch it lifts from and settles into.
            var curl = Leafing.Bend(v, side, t, stone.Beam, studio);
            double lift = Sin(PI * t);
            children.Add(new IgnorePointer(child: new CustomPaint(painter:
                new LeafShadow(v, stone.Beam, curl.Reach, curl.Height))));
            children.Add(new Positioned(left: 0, top: 0, width: 2 * w + Leafing.Gap, height: h,
                child: new IgnorePointer(child: new ExcludeSemantics(child: new Bend(curl, new Stack(children:
                [
                    new Positioned(left: 0, top: 0, width: w, height: h, child:
                        Paper(Index(side, spread), side, w, h, lift, false, textScale, true)),
                    new Positioned(left: w + Leafing.Gap, top: 0, width: w, height: h, child:
                        Paper(Index(-side, spread + side), -side, w, h, lift, false, textScale, true))
                ]))))));
        }
        return new Stack(fit: StackFit.expand, children: children);
    }

    // Room the inline initial takes ahead of the first line, with the word
    // space after it when the initial is a word of its own, as in "I laid".
    private static double Lead(Entry entry)
    {
        double Width(string text, bool bold) =>
            TextPainter.computeWidth(new TextSpan(text: text, style: Type.Face(Body, Ink, bold: bold)), TextDirection.ltr);
        double initial = Width(entry.Story[..1], true);
        return entry.Story.Length > 1 && entry.Story[1] == ' ' ? initial + Width("a a", false) - Width("aa", false) : initial;
    }

    private void AddPlate(List<Widget> children, int index, double w, double h, double top, bool small, double scale)
    {
        bool specimen = index == Stone.ControlsSpread * 2;
        children.Add(new CustomPaint(painter: new Plate(index - Pages.Length, specimen)));
        if (!small)
        {
            children.Add(new Positioned(left: 0, right: 0, top: top + 38,
                child: new Text(specimen ? "The specimen" : "Studies in light", textAlign: TextAlign.center,
                    maxLines: 1, style: Type.Face(Min(w * .082, 33) / scale, Ink, italic: true))));
            if (specimen && h > 460)
                children.Add(new Positioned(left: 0, right: 0, bottom: h * .105,
                    child: new Text($"{stone.Mineral}   ·   {stone.Make}", textAlign: TextAlign.center,
                        style: Type.Face(15, Tone.Quiet, italic: true))));
        }
        if (!specimen) return;
        // Keep the two ink samples inside the stone even with large UI text.
        double center = h * BookView.PlateCenter;
        children.Add(new Positioned(top: center - 18, left: 0, right: 0,
            child: new Text("a thread of light", textAlign: TextAlign.center, style: Type.Face(17 / scale, Ink, italic: true))));
        children.Add(new Positioned(top: center + 4, left: 0, right: 0,
            child: new Row(mainAxisAlignment: MainAxisAlignment.center, children:
            [
                new Text("ruby   ", style: Type.Face(16 / scale, 0xffee2b2f, italic: true)),
                new Text("sapphire", style: Type.Face(16 / scale, 0xff1450dc, italic: true))
            ])));
    }

    private Widget Paper(int index, int side, double w, double h, double lift, bool interactive, double textScale, bool plain)
    {
        double inset = Clamp(w * .125, 16, 60);
        bool small = h < 360 || w < 260;
        double top = small ? 14 : h * .072;
        var children = new List<Widget>
        {
            new CustomPaint(painter: new Sheet(stone.View, side, lift, top, small, stone.Beam, plain, stone.Fidelity(dpr).Studio, stone.Fidelity(dpr).Window))
        };
        if (!small)
        {
            string head = index >= Pages.Length ? (side < 0 ? "O P T I C S" : "L A P I D A R Y")
                : side < 0 ? "A   L A P I D A R Y" : "F I E L D   N O T E S";
            children.Add(new Positioned(top: top, left: inset, right: inset,
                child: new Text(head, textAlign: TextAlign.center, style: Type.Face(9.5, 0xff8b7655, bold: true, spacing: 1.4))));
            children.Add(new Positioned(bottom: 16, left: 0, right: 0,
                child: new Text($"{index + 1}", textAlign: TextAlign.center, style: Type.Face(12.5, 0xff8b7655, italic: true))));
        }
        if (index >= Pages.Length)
        {
            if (index == Stone.ControlsSpread * 2 + 1)
            {
                // The controls are always on the resting sheet, never in the strip painter.
                double margin = Min(inset, 42);
                children.Add(new Positioned(top: small ? (stone.View.Wide ? 10 : stone.View.Gutter + 8) : top + 32,
                    left: margin, right: margin, bottom: small ? 10 : 38, child: controls!));
            }
            else AddPlate(children, index, w, h, top, small, textScale);
            return new Stack(fit: StackFit.expand, children: children);
        }
        var entry = Pages[index];
        double firstLine = top + (small ? 46 : 104);
        double bottom = small ? 53 : 84;
        double pitch = Body * Leading * textScale;
        double measure = Floor((w - 2 * inset) / textScale);
        int lines = Max(1, (int)((h - bottom - firstLine) / pitch));
        // Two lines of text sit beside the dropped capital.
        bool capital = lines > CapLines && !small;
        double capSize = 60.5, indent = 0;
        var capFace = Type.Face(capSize, 0xff7c3a2c, height: 1);
        if (capital)
            indent = Ceiling(TextPainter.computeWidth(new TextSpan(text: entry.Story[..1], style: capFace), TextDirection.ltr) + 7);
        if (!typeset.TryGetValue((index, measure, indent, lines), out var story))
        {
            if (typeset.Count >= 48) typeset.Clear();
            story = Compose(entry, measure, indent, lines);
            typeset[(index, measure, indent, lines)] = story;
        }
        var red = Type.Face(17, 0xffee2b2f, italic: true);
        var blue = Type.Face(17, 0xff1450dc, italic: true);
        bool editable = index == 1 && interactive;
        Widget memo = new Stack(fit: StackFit.expand, children:
        [
            new Center(child: new Align(alignment: Alignment.centerLeft,
                child: new Text(entry.Red, style: red, maxLines: 1))),
            new Align(alignment: Alignment.centerLeft, child: editable
                ? new Semantics(container: true, label: "Margin note", child: new TextField(
                    controller: note, focusNode: editor, style: blue, cursorColor: new Color(0xff161220),
                    decoration: new InputDecoration(isCollapsed: true, border: InputBorder.none,
                        contentPadding: EdgeInsets.zero)))
                : new Text(index == 1 ? note.text : entry.Blue, style: blue, maxLines: 1))
        ]);
        children.Add(new Positioned(top: top + (small ? 0 : 38), left: inset / 2, right: inset / 2,
            child: new Text(entry.Title, textAlign: TextAlign.center, maxLines: 1,
                style: Type.Face(small ? 23 : Min(w * .082, 37), 0xff2f221b, italic: side > 0, spacing: -.2))));
        if (!capital)
            children.Add(new Positioned(top: firstLine, left: inset, child: new Text(entry.Story[..1],
                style: Type.Face(Body, 0xff7c3a2c, bold: true, height: Leading))));
        else
            children.Add(new Positioned(top: firstLine + (2 * pitch - capSize * textScale) * .5 - 1.5 * textScale, left: inset - 2,
                child: new Text(entry.Story[..1], style: capFace)));
        for (int i = 0; i < story.Lines.Length; i++)
        {
            double shift = i < CapLines && capital ? indent * textScale
                : i == 0 ? Lead(entry) * textScale : 0;
            children.Add(new Positioned(top: firstLine + i * pitch, left: inset + shift, child: new Text(story.Lines[i],
                style: Type.Face(Body, Ink, height: Leading, words: story.Gaps[i]), maxLines: 1, softWrap: false)));
        }
        children.Add(new Positioned(left: side < 0 ? inset : Max(inset, w - inset - 132), right: inset,
            bottom: small ? 6 : 34, height: 44, child: Transform.CreateRotate(angle: -.058, child: memo)));
        return new Stack(fit: StackFit.expand, children: children);
    }
}
