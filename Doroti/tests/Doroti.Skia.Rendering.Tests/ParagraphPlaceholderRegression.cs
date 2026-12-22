using Doroti.Skia.Rendering;
using Doroti.Ui;

/// <summary>The place a paragraph leaves for a widget. It runs on the default and on the shaped layout.</summary>
internal static class ParagraphPlaceholderRegression
{
    private const string Object = "\uFFFC";
    private static readonly TextStyle Style = new(fontSize: 20);

    internal static void Run()
    {
        using var renderer = new SkiaSceneRenderer(1, new ShadowPictureRegression.Host(), null, null, "test", "test", "test");
        var invocation = DorotiUiInvocation.Managed("paragraph placeholder regression");
        Paragraph Layout(double width, long? maxLines, TextAlign align, params ParagraphTextRun[] runs) => renderer.Layout(
            new(string.Concat(runs.Select(run => run.Text)), width, null, 20, maxLines, TextAlign: align, TextRuns: runs), invocation);
        ParagraphTextRun Text(string text) => new(text, Style);

        using var plain = Layout(double.PositiveInfinity, null, TextAlign.left, Text("word"));
        var font = plain.computeLineMetrics()[0];
        var wordWidth = plain.maxIntrinsicWidth;

        // The placeholder is higher than the text, so it decides the extent on its side of the baseline.
        foreach (var (alignment, top, bottom) in new[]
        {
            (PlaceholderAlignment.baseline, -70.0, 30.0),
            (PlaceholderAlignment.aboveBaseline, -100.0, 0.0),
            (PlaceholderAlignment.belowBaseline, 0.0, 100.0),
            (PlaceholderAlignment.top, -font.ascent, 100 - font.ascent),
            (PlaceholderAlignment.bottom, font.descent - 100, font.descent),
            (PlaceholderAlignment.middle, -(100 + font.ascent - font.descent) / 2, (100 - font.ascent + font.descent) / 2),
        })
        {
            using var paragraph = Layout(double.PositiveInfinity, null, TextAlign.left,
                Text("word"), Placeholder(40, 100, alignment, 70), Text("word"));
            var line = paragraph.computeLineMetrics().Single();
            var box = paragraph.getBoxesForPlaceholders().Single();
            Near(wordWidth, box.left, $"{alignment}: left");
            Near(wordWidth + 40, box.right, $"{alignment}: right");
            Near(top, box.top - line.baseline, $"{alignment}: top");
            Near(bottom, box.bottom - line.baseline, $"{alignment}: bottom");
            Near(Math.Max(font.ascent, -top), line.ascent, $"{alignment}: line ascent");
            Near(Math.Max(font.descent, bottom), line.descent, $"{alignment}: line descent");
            Near(line.height, paragraph.height, $"{alignment}: height");
            Near(line.ascent, paragraph.alphabeticBaseline, $"{alignment}: baseline of the paragraph");
            Near(2 * wordWidth + 40, paragraph.maxIntrinsicWidth, $"{alignment}: natural width");
        }

        // A small one alone does not get the height of the text.
        using var alone = Layout(double.PositiveInfinity, null, TextAlign.left, Placeholder(5, 4, PlaceholderAlignment.bottom, 4));
        Near(font.descent, alone.computeLineMetrics()[0].descent, "a placeholder alone: descent");
        Check(alone.height < font.height, "a placeholder alone: height");

        // Three in two words of width: each side of a placeholder is a place to break the line.
        using var wrapped = Layout(100, null, TextAlign.left, Placeholder(60, 30, PlaceholderAlignment.aboveBaseline, 30),
            Placeholder(60, 50, PlaceholderAlignment.aboveBaseline, 50), Text("\n"), Placeholder(100, 10, PlaceholderAlignment.aboveBaseline, 10));
        var boxes = wrapped.getBoxesForPlaceholders();
        Check(wrapped.numberOfLines == 3 && boxes.Count == 3, $"one line for each: {wrapped.numberOfLines}, {boxes.Count}");
        Check(boxes.All(box => box.left == 0), "each stands at the left edge");
        Near(30, boxes[0].bottom, "first line");
        Near(30, boxes[1].top, "second line follows the first");
        Near(50, boxes[1].bottom - boxes[1].top, "second line");
        Near(100, wrapped.minIntrinsicWidth, "the widest placeholder is the smallest width");

        using var limited = Layout(100, 1, TextAlign.left, Placeholder(60, 30, PlaceholderAlignment.bottom, 30),
            Placeholder(60, 30, PlaceholderAlignment.bottom, 30));
        Check(limited.didExceedMaxLines && limited.getBoxesForPlaceholders().Count == 1, "a cut off placeholder has no box");

        using var right = Layout(200, null, TextAlign.right, Placeholder(60, 30, PlaceholderAlignment.bottom, 30));
        Near(140, right.getBoxesForPlaceholders()[0].left, "right alignment");

        // The character itself is not a placeholder.
        using var literal = Layout(100, null, TextAlign.left, Text(Object));
        Check(literal.getBoxesForPlaceholders().Count == 0, "an object character in a text");
        Console.WriteLine("PASS: paragraph placeholders: alignment, line height, wrapping and line limit");
    }

    private static ParagraphTextRun Placeholder(double width, double height, PlaceholderAlignment alignment, double baselineOffset) =>
        new(Object, Style) { Placeholder = new(width, height, alignment, baselineOffset, TextBaseline.alphabetic) };

    private static void Near(double expected, double actual, string message) =>
        Check(Math.Abs(expected - actual) < 0.01, $"{message}: expected {expected}, got {actual}");

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
