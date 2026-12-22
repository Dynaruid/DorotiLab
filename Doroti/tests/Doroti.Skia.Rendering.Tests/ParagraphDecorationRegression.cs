using Doroti.Hosting;
using Doroti.Skia.Rendering;
using Doroti.Ui;
using SkiaSharp;
using Gradient = Doroti.Ui.Gradient;
using UiImage = Doroti.Ui.Image;

/// <summary>
/// The background, the shadows and the lines of a text style, checked by pixel. It runs on the
/// default and on the shaped layout.
/// </summary>
internal sealed class ParagraphDecorationRegression : IDisposable
{
    private const int Width = 420, Height = 280, Scale = 4;
    private const string Roboto = "decoration-test";
    private const double Size = 56;
    private static readonly Offset Origin = new(20, 30);
    private static readonly Color Clear = new(0x00000000), Black = new(0xff000000), Red = new(0xffff0000),
        Green = new(0xff00ff00), Yellow = new(0xffffff00);
    private static readonly DorotiUiInvocation Invocation = DorotiUiInvocation.Managed("paragraph decoration regression");

    // From the tables of the font file, in 1/2048 em. Its height is the platform's choice between two tables.
    private const double Underline = 150 / 2048.0, UnderlineThickness = 100 / 2048.0,
        LineThrough = -512 / 2048.0, LineThroughThickness = 102 / 2048.0;

    private readonly SkiaSceneRenderer _renderer = new(1, new ShadowPictureRegression.Host(), null, null, "test", "test", "test");
    private readonly List<string> _failures = [];
    private int _checks;

    internal static void Run()
    {
        using var test = new ParagraphDecorationRegression();
        test._renderer.RegisterFontAsync(File.ReadAllBytes("samples/DorotiTestbedApp/assets/fonts/Roboto-regular.ttf"), Roboto)
            .GetAwaiter().GetResult();
        test.Lines();
        test.LineStyles();
        test.LineExtents();
        test.Backgrounds();
        test.Shadows();
        test.Recordings();
        if (test._failures.Count != 0)
            throw new InvalidOperationException($"{test._failures.Count} of {test._checks} checks of text decorations failed:\n  "
                + string.Join("\n  ", test._failures));
        Console.WriteLine($"PASS: {test._checks} pixel checks of text backgrounds, shadows and decorations: placement, styles, "
            + "wrapping, placeholders, directions and recordings");
    }

    public void Dispose() => _renderer.Dispose();

    private void Lines()
    {
        var ascent = FontHeight(Size).Ascent / Size;
        foreach (var (name, decoration, position, thickness) in new[]
        {
            ("underline", TextDecoration.underline, Underline, UnderlineThickness),
            ("overline", TextDecoration.overline, -ascent, UnderlineThickness),
            ("line-through", TextDecoration.lineThrough, LineThrough, LineThroughThickness),
        })
        {
            foreach (var multiplier in new[] { 1.0, 2.5 })
            {
                using var paragraph = Layout(Run("Hamburg", Style(Clear, decoration, Red, thickness: multiplier)));
                using var pixels = Draw(paragraph);
                var baseline = Origin.dy + paragraph.alphabeticBaseline;
                var half = thickness * Size * multiplier / 2;
                Near(Rect.fromLTRB(Origin.dx, baseline + position * Size - half, Origin.dx + paragraph.maxIntrinsicWidth,
                    baseline + position * Size + half), Bounds(pixels, IsRed), $"{name} x {multiplier}");
            }
        }

        using var all = Layout(Run("Hamburg", Style(Clear, TextDecoration.combine(
            [TextDecoration.underline, TextDecoration.overline, TextDecoration.lineThrough]), Red)));
        using (var pixels = Draw(all))
            Equal(3, Runs(pixels, IsRed, vertical: true, Origin.dx + 40).Count, "three lines at once");

        // Without a color of its own the line has the color of the text, and it is on top of the glyphs.
        using var colored = Layout(Run("Hamburg", Style(Red, TextDecoration.lineThrough)));
        using (var pixels = Draw(colored))
            Near(colored.maxIntrinsicWidth, Row(pixels, IsRed, Origin.dy + colored.alphabeticBaseline + LineThrough * Size), "the color of the text");
        using var foreground = Layout(Run("Hamburg", new TextStyle(foreground: new Paint { color = Red }, fontFamily: Roboto,
            fontSize: Size, decoration: TextDecoration.underline)));
        using (var pixels = Draw(foreground))
            Near(foreground.maxIntrinsicWidth, Row(pixels, IsRed, Origin.dy + foreground.alphabeticBaseline + Underline * Size), "the color of the foreground");
        using var above = Layout(Run("Hamburg", Style(Black, TextDecoration.lineThrough, Red)));
        using (var pixels = Draw(above))
            Near(above.maxIntrinsicWidth, Row(pixels, IsRed, Origin.dy + above.alphabeticBaseline + LineThrough * Size), "the line is above the glyphs");

        using var plain = Layout(Run("Hamburg", Style(Black)));
        using var none = Layout(Run("Hamburg", Style(Black, TextDecoration.none, Red, shadows: [])));
        using var hairline = Layout(Run("Hamburg", Style(Black, TextDecoration.underline, Red, thickness: 0)));
        using var expected = Draw(plain);
        foreach (var (paragraph, name) in new[] { (none, "TextDecoration.none"), (hairline, "no thickness") })
            using (var pixels = Draw(paragraph))
                Check(Same(expected, pixels), $"{name} leaves only the glyphs");
        // Paragraphs with the same text share their layout, but not their decoration.
        using var again = Layout(Run("Hamburg", Style(Black, TextDecoration.underline, Red)));
        using var underlined = Draw(again);
        Check(!Same(expected, underlined), "the same text with a line");
    }

    private void LineStyles()
    {
        const double unit = Size / 14;
        SKBitmap Styled(TextDecorationStyle style, out double y, out double right)
        {
            using var paragraph = Layout(Run("Hamburg", Style(Clear, TextDecoration.underline, Red, style)));
            y = Origin.dy + paragraph.alphabeticBaseline + Underline * Size;
            right = Origin.dx + paragraph.maxIntrinsicWidth;
            return Draw(paragraph);
        }

        using (var pixels = Styled(TextDecorationStyle.doubleLine, out var y, out _))
        {
            var lines = Runs(pixels, IsRed, vertical: true, Origin.dx + 40);
            Equal(2, lines.Count, "double: two lines");
            if (lines.Count == 2) Near(3, lines[1].Start - lines[0].Start, "double: distance");
            Near(y - UnderlineThickness * Size / 2, lines.Count == 0 ? 0 : lines[0].Start, "double: the first one is the solid line");
        }
        foreach (var (style, on, off) in new[] { (TextDecorationStyle.dotted, unit, 1.5 * unit), (TextDecorationStyle.dashed, 4 * unit, 2 * unit) })
        {
            using var pixels = Styled(style, out var y, out var right);
            var dashes = Runs(pixels, IsRed, vertical: false, y);
            Equal((int)Math.Ceiling((right - Origin.dx) / (on + off)), dashes.Count, $"{style}: count");
            for (var i = 0; i < dashes.Count; i++)
            {
                Near(Origin.dx + i * (on + off), dashes[i].Start, $"{style}: start of {i}");
                Near(Math.Min(right, Origin.dx + i * (on + off) + on), dashes[i].End, $"{style}: end of {i}");
            }
        }
        using (var pixels = Styled(TextDecorationStyle.wavy, out var y, out var right))
        {
            // Half a wave is two thicknesses long, and its curve reaches half a thickness from the middle.
            const double thickness = UnderlineThickness * Size;
            var bounds = Bounds(pixels, IsRed);
            // The ends are cut across the slope of the curve, so a corner sticks out.
            Near(Origin.dx - thickness * .35, bounds.left, "wavy: left");
            Near(right, bounds.right, "wavy: right", thickness * .35);
            Near(y - thickness, bounds.top, "wavy: top");
            Near(y + thickness, bounds.bottom, "wavy: bottom");
            for (var i = 0; i < 8; i++)
            {
                var ink = Runs(pixels, IsRed, vertical: true, Origin.dx + thickness * (2 * i + 1));
                Near(i % 2 == 0 ? y - thickness : y, ink.Count == 0 ? 0 : ink[0].Start, $"wavy: half wave {i}");
            }
        }
        // More waves than a frame can take.
        using var extreme = Layout(Run("Hamburg", Style(Clear, TextDecoration.underline, Red, TextDecorationStyle.wavy, 1e-6)));
        using var drawn = Draw(extreme);
        _checks++;
    }

    // What a line covers is what the boxes of its text cover, without the spaces that hang after the line.
    private void LineExtents()
    {
        var plain = Style(Clear);
        var line = Style(Clear, TextDecoration.underline, Red);
        Extent("a part of a text", 1000, TextAlign.left, TextDirection.ltr, Run("one ", plain), Run("two", line), Run(" three", plain));
        Extent("a space inside", 1000, TextAlign.left, TextDirection.ltr, Run("one", plain), Run(" two ", line), Run("three", plain));
        Extent("spacing", 1000, TextAlign.left, TextDirection.ltr, Run("one", plain),
            Run("two two", new TextStyle(color: Clear, decoration: TextDecoration.underline, decorationColor: Red, fontFamily: Roboto,
                fontSize: Size, letterSpacing: 3, wordSpacing: 9)));
        foreach (var align in new[] { TextAlign.left, TextAlign.center, TextAlign.right, TextAlign.justify })
            Extent($"wrapped, {align}", 230, align, TextDirection.ltr, Run("one two  ", line), Run("three\nfour", line));
        Extent("a justified space", 230, TextAlign.justify, TextDirection.ltr, Run("one ", line), Run("two  three", plain));
        Extent("a placeholder", 1000, TextAlign.left, TextDirection.ltr, Run("a", line), Placeholder(line, 50, 20), Run("b", line));
        Extent("mixed directions", 1000, TextAlign.left, TextDirection.ltr,
            Run("ab \u05d0\u05d1", plain), Run("\u05d2\u05d3 cd", line), Run(" ef", plain));
        Extent("right to left", 230, TextAlign.start, TextDirection.rtl, Run("\u05d0\u05d1\u05d2 \u05d3\u05d4  \u05d5\u05d6\u05d7 ab", line));

        // One font places the line, so it does not jump at a fallback font.
        using var mixed = Layout(Run("ab\ud55c\uae00cd", line));
        using (var pixels = Draw(mixed))
            Near(UnderlineThickness * Size, Bounds(pixels, IsRed) is var ink ? ink.bottom - ink.top : 0, "a fallback font");

#if DOROTI_SHAPED_PARAGRAPHS
        using var cut = Layout(200, TextAlign.left, TextDirection.ltr, "\u2026", 1, Run("one ", plain), Run("two three", line));
        using (var pixels = Draw(cut))
        {
            var metrics = cut.computeLineMetrics().Single();
            Check(cut.didExceedMaxLines, "the ellipsis is there");
            Near(Origin.dx + metrics.left + metrics.width, Bounds(pixels, IsRed).right, "the ellipsis has the line of its text");
        }
#endif

        void Extent(string name, double width, TextAlign align, TextDirection direction, params ParagraphTextRun[] runs)
        {
            using var paragraph = Layout(width, align, direction, null, null, runs);
            using var pixels = Draw(paragraph);
            var metrics = paragraph.computeLineMetrics();
            var lines = 0;
            foreach (var row in metrics)
            {
                var expected = new List<(double Start, double End)>();
                var offset = 0;
                foreach (var run in runs)
                {
                    if (run.Style.decoration is not null)
                        foreach (var box in paragraph.getBoxesForRange(offset, offset + run.Text.Length))
                            if (box.top < row.baseline && box.bottom > row.baseline - 1)
                                expected.Add((Math.Max(box.left, row.left), Math.Min(box.right, row.left + row.width)));
                    offset += run.Text.Length;
                }
                expected = Merge(expected);
                var actual = Runs(pixels, IsRed, vertical: false, Origin.dy + row.baseline + Underline * Size);
                Equal(expected.Count, actual.Count, $"{name}: pieces of line {lines}");
                for (var i = 0; i < Math.Min(expected.Count, actual.Count); i++)
                {
                    Near(Origin.dx + expected[i].Start, actual[i].Start, $"{name}: start of piece {i} of line {lines}", .5);
                    Near(Origin.dx + expected[i].End, actual[i].End, $"{name}: end of piece {i} of line {lines}", .5);
                }
                lines++;
            }
        }
    }

    private void Backgrounds()
    {
        var plain = Style(Black);
        var font = FontHeight(Size);
        using var part = Layout(Run("Hg ", plain), Run("jump", Style(Black, background: Yellow)), Run(" x", plain));
        using (var pixels = Draw(part))
        {
            var box = part.getBoxesForRange(3, 7);
            var baseline = Origin.dy + part.alphabeticBaseline;
            Near(Rect.fromLTRB(Origin.dx + box.Min(item => item.left), baseline - font.Ascent, Origin.dx + box.Max(item => item.right),
                baseline + font.Descent), Bounds(pixels, IsYellow), "the box of the run");
            using var alone = Layout(Run("Hg jump x", plain));
            using var without = Draw(alone);
            Check(Count(pixels, IsBlack) == Count(without, IsBlack), "the glyphs are above the background");
        }

        // The background is as high as its own text, not as the line.
        var small = new TextStyle(color: Clear, fontFamily: Roboto, fontSize: Size / 2, background: new Paint { color = Yellow });
        var smallFont = FontHeight(Size / 2);
        using var sizes = Layout(Run("Hg", plain), Run("jump", small));
        using (var pixels = Draw(sizes))
        {
            var bounds = Bounds(pixels, IsYellow);
            var baseline = Origin.dy + sizes.alphabeticBaseline;
            Near(baseline - smallFont.Ascent, bounds.top, "small text: top");
            Near(baseline + smallFont.Descent, bounds.bottom, "small text: bottom");
        }
        using var tall = Layout(Run("Hg", new TextStyle(color: Clear, fontFamily: Roboto, fontSize: Size, height: 2,
            background: new Paint { color = Yellow })));
        using (var pixels = Draw(tall))
            Near(Rect.fromLTWH(Origin.dx, Origin.dy, tall.maxIntrinsicWidth, 2 * Size), Bounds(pixels, IsYellow), "a height multiplier");

        using var placeholder = Layout(Placeholder(new TextStyle(fontFamily: Roboto, fontSize: 10, background: new Paint { color = Yellow }), 60, 80));
        using (var pixels = Draw(placeholder))
            Near(Rect.fromLTWH(Origin.dx, Origin.dy, 60, 80), Bounds(pixels, IsYellow), "a placeholder");

        using var wrapped = Layout(150, TextAlign.left, TextDirection.ltr, null, null, Run("one   three", Style(Clear, background: Yellow)));
        using (var pixels = Draw(wrapped))
        {
            var lines = wrapped.computeLineMetrics();
            Equal(2, lines.Count, "two lines");
            foreach (var line in lines)
                Near(line.width, Row(pixels, IsYellow, Origin.dy + line.baseline - 5), "no background under hanging spaces", .5);
        }

        // All of the paint counts, not only its color.
        var gradient = Gradient.linear(new Offset(Origin.dx, 0), new Offset(Origin.dx + 200, 0), [Red, Red, Yellow, Yellow], [0, .5, .5, 1]);
        using var shaded = Layout(200, TextAlign.left, TextDirection.ltr, null, null, Placeholder(
            new TextStyle(fontFamily: Roboto, fontSize: 10, background: new Paint { shader = gradient }), 200, 40));
        using (var pixels = Draw(shaded))
        {
            Near(Rect.fromLTWH(Origin.dx, Origin.dy, 100, 40), Bounds(pixels, IsRed), "a gradient, first half");
            Near(Rect.fromLTWH(Origin.dx + 100, Origin.dy, 100, 40), Bounds(pixels, IsYellow), "a gradient, second half");
        }
    }

    private void Shadows()
    {
        // Without a blur a shadow is the text again, in another place and color.
        foreach (var spacing in new double?[] { null, 2.5 })
        {
            using var shadow = Layout(Run("Shadow", Shadowed(Clear, spacing, new Shadow(Red, new Offset(7, -5), 0))));
            using var text = Layout(Run("Shadow", Shadowed(Red, spacing)));
            using var actual = Draw(shadow);
            using var expected = Draw(text, Origin + new Offset(7, -5));
            Check(Same(expected, actual), $"a sharp shadow, letter spacing {spacing}");
        }

        using var layered = Layout(Run("Shadow", Shadowed(Black, null, new Shadow(Green, new Offset(4, 0), 0), new Shadow(Red, new Offset(4, 0), 0))));
        using (var pixels = Draw(layered))
        {
            Equal(0, Count(pixels, color => color is { Green: > 200, Red: < 60, Blue: < 60 }), "a later shadow covers an earlier one");
            using var alone = Layout(Run("Shadow", Style(Black)));
            using var without = Draw(alone);
            Equal(Count(without, IsBlack), Count(pixels, IsBlack), "the glyphs are above the shadows");
            Check(Count(pixels, IsRed) > 0, "the last shadow is visible");
        }

        // A blur keeps the amount of ink and spreads it.
        using var sharp = DrawStyled(Shadowed(Clear, null, new Shadow(Red, new Offset(10, 10), 0)));
        using var soft = DrawStyled(Shadowed(Clear, null, new Shadow(Red, new Offset(10, 10), 8)));
        static bool Tinted(SKColor color) => color.Green < 250;
        var inner = Bounds(sharp, Tinted);
        var outer = Bounds(soft, Tinted);
        Check(outer.left < inner.left - 4 && outer.top < inner.top - 4 && outer.right > inner.right + 4 && outer.bottom > inner.bottom + 4,
            $"a blurred shadow is wider: {inner} and {outer}");
        Check(Ink(soft) > 0 && Math.Abs(Ink(soft) / Ink(sharp) - 1) < .05, $"a blur keeps the ink: {Ink(soft)} and {Ink(sharp)}");
        using var invisible = DrawStyled(Shadowed(Black, null, new Shadow(Red, Offset.zero, 0)));
        using var bare = DrawStyled(Style(Black));
        Check(Same(invisible, bare), "a shadow exactly under the text");
        // The paint of a color is shared: text drawn after the first blurred shadow of its color is sharp.
        using var after = Layout(Run("Shadow", Style(Green)));
        using var first = Draw(after);
        DrawStyled(Shadowed(Clear, null, new Shadow(Green, new Offset(10, 10), 8))).Dispose();
        using var second = Draw(after);
        Check(Same(first, second), "text after a shadow of its color");

        SKBitmap DrawStyled(TextStyle style)
        {
            using var paragraph = Layout(Run("Shadow", style));
            return Draw(paragraph);
        }
        static TextStyle Shadowed(Color color, double? spacing, params Shadow[] shadows) =>
            new(color: color, fontFamily: Roboto, fontSize: Size, letterSpacing: spacing, shadows: shadows);
        static double Ink(SKBitmap bitmap)
        {
            var sum = 0L;
            foreach (var color in bitmap.GetPixelSpan()) sum += 255 - color;
            return sum;
        }
    }

    private void Recordings()
    {
        // A picture keeps the paint it was recorded with.
        var paint = new Paint { color = Yellow };
        using var text = Layout(Run("Hg", new TextStyle(color: Clear, fontFamily: Roboto, fontSize: Size, background: paint)));
        using (var picture = Record(text, Origin))
        {
            paint.color = Red;
            using var pixels = Play(picture, null);
            Check(Count(pixels, IsYellow) > 0 && Count(pixels, IsRed) == 0, "a background after its paint changed");
        }

        // The image of a background lives as long as the frame that shows it.
        var image = Decode();
        using (var filled = Layout(Placeholder(new TextStyle(fontFamily: Roboto, fontSize: 10,
            background: new Paint { shader = new ImageShader(image, TileMode.repeated, TileMode.repeated, Matrix4.identity()) }), 60, 40)))
        {
            using var picture = Record(filled, Origin);
            var builder = new SceneBuilder(1);
            builder.addPicture(Offset.zero, picture);
            using var scene = builder.build();
            using var submission = new DorotiSceneSubmission(scene, null);
            image.Dispose();
            using var pixels = Play(submission.Scene.Commands, 1);
            Check(Bounds(pixels, IsRed, 1) == Rect.fromLTWH(Origin.dx, Origin.dy, 60, 40), "a background after its image is gone");
        }

        // A retained picture that knows its bounds keeps what lies beyond them, also where the text itself is clipped away.
        foreach (var (name, style) in new[]
        {
            ("shadow", new TextStyle(color: Black, fontFamily: Roboto, fontSize: Size, shadows: [new(Red, new Offset(90, 70), 3)])),
            ("two lines", new TextStyle(color: Black, fontFamily: Roboto, fontSize: 12, decoration: TextDecoration.underline,
                decorationColor: Red, decorationStyle: TextDecorationStyle.doubleLine, decorationThickness: 4)),
            ("one line", Style(Black, TextDecoration.underline, Red)),
        })
        {
            using var paragraph = Layout(Run("Hg", style));
            using var picture = Record(paragraph, Origin);
            using var direct = Play(picture, null);
            Check(Count(direct, color => color.Red > color.Green + 60) > 0, $"{name} is drawn");
            var bounds = Rect.fromLTWH(Origin.dx, Origin.dy, paragraph.maxIntrinsicWidth, paragraph.height);
            var below = Rect.fromLTRB(0, bounds.bottom + 1, Width, Height);
            using var directBelow = Play(picture, null, below);
            Check(name == "one line" || Count(directBelow, color => color.Red > color.Green + 60) > 0, $"{name} reaches beyond its text");
            for (var frame = 0; frame < 3; frame++)
            {
                using var retained = Play(picture, bounds);
                Check(Same(direct, retained), $"{name} in a retained picture, frame {frame}");
                using var retainedBelow = Play(picture, bounds, below);
                Check(Same(directBelow, retainedBelow), $"{name} beyond the bounds of a retained picture, frame {frame}");
            }
        }
    }

    private static ParagraphTextRun Run(string text, TextStyle style) => new(text, style);

    private static ParagraphTextRun Placeholder(TextStyle style, double width, double height) =>
        new("\uFFFC", style) { Placeholder = new(width, height, PlaceholderAlignment.aboveBaseline, height, TextBaseline.alphabetic) };

    private static TextStyle Style(Color color, TextDecoration? decoration = null, Color? decorationColor = null,
        TextDecorationStyle? style = null, double? thickness = null, Color? background = null, Shadow[]? shadows = null) =>
        new(color: color, decoration: decoration, decorationColor: decorationColor, decorationStyle: style, decorationThickness: thickness,
            fontFamily: Roboto, fontSize: Size, background: background is null ? null : new Paint { color = background }, shadows: shadows);

    private (double Ascent, double Descent) FontHeight(double size)
    {
        using var paragraph = Layout(Run("H", new TextStyle(fontFamily: Roboto, fontSize: size)));
        var line = paragraph.computeLineMetrics().Single();
        return (line.ascent, line.descent);
    }

    private Paragraph Layout(params ParagraphTextRun[] runs) =>
        Layout(double.PositiveInfinity, TextAlign.left, TextDirection.ltr, null, null, runs);

    private Paragraph Layout(double width, TextAlign align, TextDirection direction, string? ellipsis, long? maxLines, params ParagraphTextRun[] runs) =>
        _renderer.Layout(new(string.Concat(runs.Select(run => run.Text)), width, Roboto, Size, maxLines, TextAlign: align,
            TextDirection: direction, Ellipsis: ellipsis, TextRuns: runs), Invocation);

    private static Picture Record(Paragraph paragraph, Offset offset)
    {
        var recorder = new PictureRecorder();
        new Canvas(recorder).drawParagraph(paragraph, offset);
        return recorder.endRecording();
    }

    private SKBitmap Draw(Paragraph paragraph, Offset? offset = null)
    {
        using var picture = Record(paragraph, offset ?? Origin);
        return Play(picture, null);
    }

    private SKBitmap Play(Picture picture, Rect? bounds, Rect? clip = null)
    {
        var builder = new SceneBuilder(1);
        builder.pushTransform([Scale, 0, 0, 0, 0, Scale, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
        if (clip is { } visible) builder.pushClipRect(visible);
        if (bounds is { } known) builder.addPicture(Offset.zero, picture, known);
        else builder.addPicture(Offset.zero, picture);
        if (clip is not null) builder.pop();
        builder.pop();
        using var scene = builder.build();
        using var submission = new DorotiSceneSubmission(scene, null);
        return Play(submission.Scene.Commands, Scale);
    }

    private SKBitmap Play(IReadOnlyList<SceneCommand> commands, int scale)
    {
        var bitmap = new SKBitmap(Width * scale, Height * scale, SKColorType.Rgba8888, SKAlphaType.Premul);
        bitmap.Erase(SKColors.White);
        using var canvas = new SKCanvas(bitmap);
        _renderer.DrawPlatformRasterSegment(canvas, commands, Width * scale, Height * scale);
        return bitmap;
    }

    private UiImage Decode()
    {
        using var bitmap = new SKBitmap(4, 4);
        bitmap.Erase(SKColors.Red);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return _renderer.DecodeAsync(encoded.ToArray(), Invocation).AsTask().GetAwaiter().GetResult();
    }

    private static bool IsRed(SKColor color) => color is { Red: > 200, Green: < 128, Blue: < 128 };
    private static bool IsYellow(SKColor color) => color is { Red: > 200, Green: > 200, Blue: < 128 };
    private static bool IsBlack(SKColor color) => color is { Red: < 20, Green: < 20, Blue: < 20 };
    private static bool Same(SKBitmap a, SKBitmap b) => a.GetPixelSpan().SequenceEqual(b.GetPixelSpan());

    private static SKColor Pixel(ReadOnlySpan<byte> pixels, int index) => new(pixels[4 * index], pixels[4 * index + 1], pixels[4 * index + 2]);

    private static int Count(SKBitmap bitmap, Func<SKColor, bool> match)
    {
        var pixels = bitmap.GetPixelSpan();
        var count = 0;
        for (var i = 0; i < bitmap.Width * bitmap.Height; i++)
            if (match(Pixel(pixels, i))) count++;
        return count;
    }

    // The matching pixels, in logical units.
    private static Rect Bounds(SKBitmap bitmap, Func<SKColor, bool> match, int scale = Scale)
    {
        var pixels = bitmap.GetPixelSpan();
        int left = bitmap.Width, top = bitmap.Height, right = 0, bottom = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (!match(Pixel(pixels, y * bitmap.Width + x))) continue;
                (left, top) = (Math.Min(left, x), Math.Min(top, y));
                (right, bottom) = (Math.Max(right, x + 1), Math.Max(bottom, y + 1));
            }
        return right == 0 ? Rect.zero : Rect.fromLTRB((double)left / scale, (double)top / scale, (double)right / scale, (double)bottom / scale);
    }

    // The matching stretches along one column or row, in logical units.
    private static List<(double Start, double End)> Runs(SKBitmap bitmap, Func<SKColor, bool> match, bool vertical, double at)
    {
        var pixels = bitmap.GetPixelSpan();
        var runs = new List<(double, double)>();
        var line = (int)(at * Scale);
        var length = vertical ? bitmap.Height : bitmap.Width;
        var start = -1;
        for (var i = 0; i <= length; i++)
        {
            var inside = i < length && match(Pixel(pixels, vertical ? i * bitmap.Width + line : line * bitmap.Width + i));
            if (inside && start < 0) start = i;
            if (inside || start < 0) continue;
            runs.Add(((double)start / Scale, (double)i / Scale));
            start = -1;
        }
        return runs;
    }

    // The length of the matching stretch of a row, or 0 when there is a gap in it.
    private static double Row(SKBitmap bitmap, Func<SKColor, bool> match, double y) =>
        Runs(bitmap, match, vertical: false, y) is [var run] ? run.End - run.Start : 0;

    private static List<(double Start, double End)> Merge(List<(double Start, double End)> pieces)
    {
        var result = new List<(double Start, double End)>();
        foreach (var piece in pieces.Where(piece => piece.End - piece.Start > .01).OrderBy(piece => piece.Start))
        {
            if (result.Count != 0 && piece.Start - result[^1].End < .01)
                result[^1] = (result[^1].Start, Math.Max(result[^1].End, piece.End));
            else result.Add(piece);
        }
        return result;
    }

    private void Near(Rect expected, Rect actual, string message)
    {
        Near(expected.left, actual.left, message + ": left");
        Near(expected.top, actual.top, message + ": top");
        Near(expected.right, actual.right, message + ": right");
        Near(expected.bottom, actual.bottom, message + ": bottom");
    }

    private void Near(double expected, double actual, string message, double tolerance = .3) =>
        Check(Math.Abs(expected - actual) <= tolerance, $"{message}: expected {expected:0.###}, got {actual:0.###}");

    private void Equal(int expected, int actual, string message) => Check(expected == actual, $"{message}: expected {expected}, got {actual}");

    private void Check(bool value, string message)
    {
        _checks++;
        if (!value) _failures.Add(message);
    }
}
