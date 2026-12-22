using Doroti.Ui;
using SkiaSharp;
using TextStyle = Doroti.Ui.TextStyle;

namespace Doroti.Skia.Rendering;

// What a text style paints besides the glyphs, placed as SkParagraph places it for Flutter.
// A line paints all its backgrounds, then all shadows, the glyphs, and all decorations.
public sealed partial class SkiaSceneRenderer
{
    // Past this many dashes or waves the line is drawn solid, so that a tiny font size or
    // thickness across a wide run cannot stop the frame.
    private const int MaxDecorationSegments = 16_384;
    private const float DoubleLineSpacing = 3;

    // Distances from the baseline to the middle of each line, y down.
    private readonly record struct TextDecorationMetrics(
        float Underline, float Overline, float LineThrough, float Thickness, float Unit)
    {
        // SkParagraph asks the font of each glyph run, so its line jumps where a fallback font
        // takes over. Here the style's own font places the whole line.
        internal static TextDecorationMetrics Measure(SKFont font, TextStyle style)
        {
            var metrics = font.Metrics;
            var unit = font.Size / 14;
            var thickness = metrics.UnderlineThickness is > 0 and var underlined ? underlined : unit;
            if (style.decoration == TextDecoration.lineThrough && metrics.StrikeoutThickness is > 0 and var struck)
                thickness = struck;
            thickness *= (float)(style.decorationThickness ?? 1);
            return new(
                metrics.UnderlinePosition is > 0 and var below ? below : thickness,
                metrics.Ascent,
                metrics.StrikeoutPosition ?? -metrics.XHeight / 2,
                thickness,
                unit);
        }
    }

    // One thin line under or through the letters stays inside the box of the text, and so do a
    // background and filled glyphs. Shadows, outlines and the other lines can reach beyond it.
    private static bool PaintsOutsideBox(CanvasParagraphPayload text)
    {
        if (text.Backgrounds is { } backgrounds && backgrounds.Any(static paint => paint?.MaskFilter is { sigma: > 0 }))
            return true;
        if (text.Foregrounds is { } foregrounds && foregrounds.Any(static paint =>
                paint is { Style: PaintingStyle.stroke } or { MaskFilter.sigma: > 0 }))
            return true;
        if ((text.Paragraph.PaintParts & (TextPaintParts.shadows | TextPaintParts.decoration)) == 0) return false;
        foreach (var run in text.Paragraph.TextRuns)
        {
            var style = run.Style;
            if ((style.PaintParts & TextPaintParts.shadows) != 0) return true;
            if ((style.PaintParts & TextPaintParts.decoration) == 0) continue;
            if (style.decoration!.contains(TextDecoration.overline)
                || style.decorationStyle is TextDecorationStyle.doubleLine or TextDecorationStyle.wavy
                || style.decorationThickness > 1
                || style.height is < 1 and not DorotiUiLibrary.kTextHeightNone)
                return true;
        }
        return false;
    }

    // Draws one kind of part for every run of a line. Spaces that hang after the line get none.
    private void DrawLineParts(SKCanvas canvas, Paragraph paragraph, in ParagraphHostLineSnapshot line, Offset offset,
        TextPaintParts part, IReadOnlyList<PaintSnapshot?>? backgrounds)
    {
        var x = (float)(offset.dx + line.Left);
        var lineRight = (float)(offset.dx + line.Left + line.Width);
        var baseline = (float)(offset.dy + line.Baseline);
        var runStart = 0;
        for (var i = 0; i < paragraph.TextRuns.Count && runStart < line.End; i++)
        {
            var run = paragraph.TextRuns[i];
            var start = Math.Max(line.Start, runStart);
            var end = Math.Min(line.End, runStart + run.Text.Length);
            var textStart = runStart;
            runStart += run.Text.Length;
            if (end <= start) continue;

            var left = x;
            x += (float)paragraph.TextAdvance(start, end);
            var style = run.Style;
            if ((style.PaintParts & part) == 0) continue;
            var right = Math.Min(x, lineRight);
            var color = ToColor(style.foreground?.color ?? style.color ?? paragraph.color);
            if (part == TextPaintParts.background)
            {
                var extent = paragraph.BackgroundExtents?[i] ?? (line.Ascent, line.Descent);
                DrawTextBackground(canvas, backgrounds![i]!,
                    new(left, baseline - (float)extent.Ascent, right, baseline + (float)extent.Descent));
            }
            else if (part == TextPaintParts.decoration)
            {
                var metrics = TextDecorationMetrics.Measure(Resources(color).PrimaryFont.Font, style);
                DrawTextDecoration(canvas, style, metrics, color, left, right, baseline);
            }
            else if (run.Placeholder is null)
            {
                var text = run.Text[(start - textStart)..(end - textStart)];
                foreach (var shadow in style.shadows!)
                {
                    if (!IsVisible(shadow)) continue;
                    using var blur = ShadowBlur(shadow);
                    var resources = Resources(ToColor(shadow.color));
                    resources.Paint.MaskFilter = blur;
                    try
                    {
                        resources.DrawText(canvas, text, left + (float)shadow.offset.dx, baseline + (float)shadow.offset.dy);
                    }
                    finally
                    {
                        // Text without a shadow uses the same paint.
                        resources.Paint.MaskFilter = null;
                    }
                }
            }

            TextRenderResources Resources(SKColor value) => GetTextRenderResources(style.fontFamily ?? paragraph.fontFamily,
                (float)(style.fontSize ?? paragraph.fontSize), value, style);
        }
    }

    private void DrawTextBackground(SKCanvas canvas, PaintSnapshot background, SKRect box)
    {
        if (box.Width <= 0 || box.Height <= 0) return;
        using var paint = ToPaint(background);
        canvas.DrawRect(box, paint);
    }

    private static bool IsVisible(Shadow shadow) => shadow.offset != Offset.zero || shadow.blurSigma > 0;

    private static SKMaskFilter? ShadowBlur(Shadow shadow) =>
        shadow.blurSigma > 0 ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)shadow.blurSigma) : null;

    private static void DrawTextDecoration(SKCanvas canvas, TextStyle style, in TextDecorationMetrics metrics,
        SKColor textColor, float left, float right, float baseline)
    {
        if (right <= left || !(metrics.Thickness > 0) || style.decoration is not { } decoration) return;
        // A fully transparent color stands for "not set" in the engine as well.
        var color = style.decorationColor is { } own && ToColor(own) is var value && value != SKColor.Empty ? value : textColor;
        using var paint = new SKPaint { Color = color, IsAntialias = true, StrokeWidth = metrics.Thickness };
        if (decoration.contains(TextDecoration.underline))
            DrawDecorationLine(canvas, paint, style.decorationStyle, metrics.Unit, left, right, baseline + metrics.Underline);
        if (decoration.contains(TextDecoration.overline))
            DrawDecorationLine(canvas, paint, style.decorationStyle, metrics.Unit, left, right, baseline + metrics.Overline);
        if (decoration.contains(TextDecoration.lineThrough))
            DrawDecorationLine(canvas, paint, style.decorationStyle, metrics.Unit, left, right, baseline + metrics.LineThrough);
    }

    private static void DrawDecorationLine(SKCanvas canvas, SKPaint paint, TextDecorationStyle? style, float unit,
        float left, float right, float y)
    {
        switch (style)
        {
            case TextDecorationStyle.doubleLine:
                DrawSolidLine(canvas, paint, left, right, y);
                DrawSolidLine(canvas, paint, left, right, y + DoubleLineSpacing);
                break;
            case TextDecorationStyle.dotted:
                DrawDashedLine(canvas, paint, left, right, y, unit, 1.5f * unit);
                break;
            case TextDecorationStyle.dashed:
                DrawDashedLine(canvas, paint, left, right, y, 4 * unit, 2 * unit);
                break;
            case TextDecorationStyle.wavy:
                DrawWavyLine(canvas, paint, left, right, y);
                break;
            default:
                DrawSolidLine(canvas, paint, left, right, y);
                break;
        }
    }

    private static void DrawSolidLine(SKCanvas canvas, SKPaint paint, float left, float right, float y)
    {
        var half = paint.StrokeWidth / 2;
        canvas.DrawRect(new SKRect(left, y - half, right, y + half), paint);
    }

    private static void DrawDashedLine(SKCanvas canvas, SKPaint paint, float left, float right, float y, float on, float off)
    {
        var count = Math.Ceiling((right - left) / (double)(on + off));
        if (!(count <= MaxDecorationSegments))
        {
            DrawSolidLine(canvas, paint, left, right, y);
            return;
        }
        var points = new SKPoint[2 * (int)count];
        for (var i = 0; i < points.Length; i += 2)
        {
            var start = left + i / 2 * (on + off);
            points[i] = new(Math.Min(start, right), y);
            points[i + 1] = new(Math.Min(start + on, right), y);
        }
        canvas.DrawPoints(SKPointMode.Lines, points, paint);
    }

    // Each half wave is one curve, as wide as two line widths. It bends up first, then down.
    private static void DrawWavyLine(SKCanvas canvas, SKPaint paint, float left, float right, float y)
    {
        var quarter = paint.StrokeWidth;
        var width = right - left;
        if (!(width / (2 * quarter) <= MaxDecorationSegments))
        {
            DrawSolidLine(canvas, paint, left, right, y);
            return;
        }
        using var builder = new SKPathBuilder();
        builder.MoveTo(left, y);
        var x = 0f;
        var bend = -1f;
        for (; x + 2 * quarter < width; x += 2 * quarter, bend = -bend)
            builder.QuadTo(left + x + quarter, y + bend * quarter, left + x + 2 * quarter, y);
        var rest = width - x;
        if (rest > 0)
            builder.QuadTo(left + x + rest / 2, y + bend * rest / 2,
                left + x + rest, y + bend * (rest - rest * rest / (2 * quarter)));
        using var path = builder.Detach();
        paint.Style = SKPaintStyle.Stroke;
        canvas.DrawPath(path, paint);
        paint.Style = SKPaintStyle.Fill;
    }
}
