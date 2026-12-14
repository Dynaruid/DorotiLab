using Doroti.Skia.Rendering;
using Doroti.Ui;

internal static class ParagraphWrapRegression
{
    internal static void Run()
    {
        using var renderer = new SkiaSceneRenderer(1, new ShadowPictureRegression.Host(), null, null, "test", "test", "test");
        var invocation = DorotiUiInvocation.Managed("paragraph wrap regression");
        const string prefix = "WGSL requires an attached ";
        using var measure = renderer.Layout(new(prefix + "G", double.PositiveInfinity, null, 14), invocation);
        using var reason = renderer.Layout(new(prefix + "GPU effect backend.", measure.maxIntrinsicWidth, null, 14), invocation);
        Check(reason.getLineBoundary(new TextPosition(0)).end == prefix.Length, "move all of GPU to the next line");
        Check(reason.getLineBoundary(new TextPosition(prefix.Length)).start == prefix.Length, "downstream wrap boundary");
        Check(reason.getLineBoundary(new TextPosition(prefix.Length, TextAffinity.upstream)).start == 0, "upstream wrap boundary");
        Check(reason.getBoxesForRange(prefix.Length, prefix.Length + 3).All(box => box.top > 0), "GPU placement");

        using var spaces = Layout("abc   GPU\nxy", 4);
        Check(spaces.numberOfLines == 3 && spaces.getLineBoundary(new TextPosition(0)).end == 6
            && spaces.longestLine == 3 && spaces.computeLineMetrics()[1].hardBreak, "hanging spaces and hard break");
        spaces.layout(new ParagraphConstraints(9));
        Check(spaces.numberOfLines == 2 && spaces.longestLine == 9, "exact fit after relayout");

        using var unbroken = Layout("a x\u00a0yz", 5);
        Check(unbroken.getLineBoundary(new TextPosition(0)).end == 2 && unbroken.minIntrinsicWidth == 4,
            "non-breaking space stays in the word");
        using var narrow = Layout("a e\u0301🙂z", 1);
        Check(narrow.numberOfLines == 4 && narrow.getLineBoundary(new TextPosition(2)).end == 4
            && narrow.getLineBoundary(new TextPosition(4)).end == 6, "emergency breaks preserve grapheme clusters");
        using var limited = Layout("one two", 5, 1);
        Check(limited.didExceedMaxLines && limited.getLineBoundary(new TextPosition(0)).end == 4
            && limited.getGlyphInfoAt(4) is null, "line limit hides the complete next word");
        Console.WriteLine("PASS: host word wrapping, line metrics, caret affinity and grapheme boundaries");
    }

    private static Paragraph Layout(string text, double width, long? limit = null)
    {
        var paragraph = new Paragraph(text, width, 12, maxLines: limit,
            codeUnitAdvances: Enumerable.Repeat(1.0, text.Length).ToArray());
        paragraph.layout(new ParagraphConstraints(width));
        return paragraph;
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
