using Doroti.Framework.Rendering;
using Doroti.Ui;
using Path = Doroti.Ui.Path;
using static System.Math;

namespace DorotiIceApp;

/// <summary>The far layer: sky, forest ridges and the frozen lake, including what the lantern
/// hides. Drawn in code, so it ships no image asset. As the Vesper shader's input the picture is
/// squeezed to leave <see cref="SceneLayout.Margin"/> on every side. Without WGSL it is given
/// <paramref name="live"/> and moves itself by the far layer's travel.</summary>
internal sealed class ForestPainter(SceneLayout layout, IceController? live = null) : CustomPainter(live?.Frame)
{
    private static Paint Fill(uint color) => new() { color = new Color(color) };
    private static double Random(int seed) => Abs(Sin(seed * 12.9898 + 4.1414) * 43758.5453) % 1;

    public override void paint(Canvas canvas, Size size)
    {
        double m = SceneLayout.Margin;
        canvas.save();
        canvas.clipRect(Rect.fromLTWH(0, 0, size.width, size.height));
        if (live is null)
        {
            canvas.scale(size.width / (size.width + 2 * m), size.height / (size.height + 2 * m));
            canvas.translate(m, m);
        }
        else
        {
            var shift = layout.Shift(live.View, layout.FarShift);
            canvas.translate(shift.X, shift.Y);
        }
        Draw(canvas);
        canvas.restore();
    }

    private void Draw(Canvas canvas)
    {
        double m = SceneLayout.Margin, w = layout.Size.X, h = layout.Size.Y, u = layout.Unit, shore = layout.Shore;
        double left = -m, right = w + m, top = -m, bottom = h + m;
        // Night: near black overhead, a cold glow where the sky meets the hills.
        canvas.drawRect(Rect.fromLTRB(left, top, right, shore + 2), new Paint
        {
            shader = Gradient.linear(new Offset(0, top), new Offset(0, shore),
                [new Color(0xff050913), new Color(0xff09142a), new Color(0xff15283b), new Color(0xff22384a)], [0, .45, .86, 1])
        });
        // The moon itself stays out of frame, up and to the left.
        canvas.drawRect(Rect.fromLTRB(left, top, right, shore + 2), new Paint
        {
            shader = Gradient.radial(new Offset(-.06 * w, .04 * h), Max(w, h) * .95,
                [new Color(0x40a2bad1), new Color(0x167f9ab5), new Color(0x00000000)], [0, .45, 1])
        });
        // Faint fixed stars; the shader adds the ones that twinkle.
        for (int i = 0; i < 60; i++)
        {
            double y = top + Random(i * 3 + 1) * (shore - .9 * u - top);
            canvas.drawCircle(new Offset(left + Random(i * 3) * (right - left), y),
                .5 + Random(i * 3 + 2) * .6, Fill((uint)(0x18 + Random(i + 90) * 0x40) << 24 | 0xd3e2f0));
        }

        // Round far hills, lightest of all, with a paler crest where the moon reaches them.
        var hills = new Path();
        hills.moveTo(left, shore + 3);
        for (double x = left; x <= right + 6; x += 6)
            hills.lineTo(x, shore - u * (.60 + .16 * Sin(x / (1.9 * u) + .8) + .07 * Sin(x / (.74 * u) + 2.3)));
        hills.lineTo(right, shore + 3);
        hills.close();
        canvas.drawPath(hills, new Paint
        {
            shader = Gradient.linear(new Offset(0, shore - .85 * u), new Offset(0, shore - .3 * u),
                [new Color(0xff26394a), new Color(0xff1b2c3c)])
        });

        // Four ridges of firs, farthest first: each one darker than the last, and mist lifts the
        // base of each off the next. The two nearest are drawn tree by tree, in tiers.
        (double rise, double tree, uint color, uint mist)[] ridges =
        [
            (.50, .06, 0xff192a39, 0x2a8ea6bd), (.33, .10, 0xff13212e, 0x227f99b2),
            (.17, .18, 0xff0c1721, 0x1a7189a3), (.03, .29, 0xff070e16, 0x12647c96)
        ];
        for (int layer = 0; layer < ridges.Length; layer++)
        {
            var (rise, tree, color, mist) = ridges[layer];
            double spacing = Max(5, tree * u * .44), step = Max(1, spacing / 7);
            double Ridge(double x) =>
                shore - rise * u - .07 * u * (.6 * Sin(x / (2.9 * u) + layer * 2.1) + .4 * Sin(x / (1.1 * u) + layer));
            var path = new Path();
            path.moveTo(left, shore + 3);
            if (layer < 2)
            {
                for (double x = left; x <= right + step; x += step)
                {
                    double cell = x / spacing + .37 * layer;
                    double tooth = 1 - Abs(cell - Floor(cell) - .5) * 2;
                    path.lineTo(x, Ridge(x) - tree * u * (.4 + .6 * Random((int)Floor(cell) * 7 + layer)) * Pow(tooth, .8));
                }
            }
            else
            {
                for (double x = left; x <= right + 8; x += 8) path.lineTo(x, Ridge(x));
            }
            path.lineTo(right, shore + 3);
            path.close();
            if (layer >= 2)
            {
                int first = (int)Floor(left / spacing) - 1, last = (int)Ceiling(right / spacing) + 1;
                for (int i = first; i <= last; i++)
                {
                    double x = (i + .5 * Random(i * 13 + layer)) * spacing;
                    double height = tree * u * (.55 + .6 * Random(i * 7 + layer * 31));
                    Fir(path, x, Ridge(x) + 2, height, height * (.27 + .08 * Random(i * 5 + 3)));
                }
            }
            canvas.drawPath(path, Fill(color));
            double band = shore - rise * u + .05 * u;
            canvas.drawRect(Rect.fromLTRB(left, band - .24 * u, right, band + .1 * u), new Paint
            {
                shader = Gradient.linear(new Offset(0, band - .24 * u), new Offset(0, band + .1 * u),
                    [new Color(mist & 0x00ffffff), new Color(mist), new Color(mist & 0x00ffffff)], [0, .7, 1])
            });
        }

        // Snow on the ice: lighter where it meets the far shore, with long pale bands of sheen.
        canvas.drawRect(Rect.fromLTRB(left, shore, right, bottom), new Paint
        {
            shader = Gradient.linear(new Offset(0, shore), new Offset(0, bottom),
                [new Color(0xff253644), new Color(0xff17242f), new Color(0xff0d1720)], [0, .3, 1])
        });
        canvas.drawRect(Rect.fromLTRB(left, shore, right, shore + .2 * u), new Paint
        {
            shader = Gradient.linear(new Offset(0, shore), new Offset(0, shore + .2 * u),
                [new Color(0x78070d14), new Color(0x00070d14)])
        });
        for (int i = 0; i < 12; i++)
        {
            double depth = Random(i * 5 + 2), y = shore + .08 * u + depth * depth * (bottom - shore) * .7;
            double x = left + Random(i * 5) * (right - left), length = (.12 + .34 * Random(i * 5 + 1)) * w;
            double thick = 1.2 + depth * 3.2;
            uint tint = (uint)(0x10 + Random(i * 5 + 3) * 0x16) << 24 | 0xb6d0e4;
            canvas.drawRRect(RRect.fromRectAndRadius(Rect.fromLTWH(x, y, length, thick), Radius.circular(thick / 2)), Fill(tint));
        }

        // The far shore catches a thin silver line. The long bright stretch of moonlight ends
        // behind the lantern's left tube until the eye moves.
        canvas.drawRect(Rect.fromLTRB(left, shore + .6, right, shore + 2.1), Fill(0x5cb4c4d1));
        double end = layout.MoonEnd, start = end - 2.9 * u;
        canvas.drawRect(Rect.fromLTRB(start, shore - 5, end + 4, shore + 9), new Paint
        {
            shader = Gradient.linear(new Offset(0, shore - 5), new Offset(0, shore + 9),
                [new Color(0x00cfe0ee), new Color(0x5ecfe0ee), new Color(0x00cfe0ee)], [0, .45, 1])
        });
        canvas.drawRect(Rect.fromLTRB(start, shore + .2, end, shore + 2.8), new Paint
        {
            shader = Gradient.linear(new Offset(start, 0), new Offset(end, 0),
                [new Color(0x00e9f1f6), new Color(0xd8e9f1f6), new Color(0xffffffff)], [0, .4, 1])
        });
        for (int i = 0; i < 7; i++)
        {
            double x = end - (.1 + 1.9 * Random(i * 11 + 4)) * u, y = shore + 4 + Random(i * 11 + 5) * .16 * u;
            canvas.drawRect(Rect.fromLTWH(x, y, 6 + 26 * Random(i * 11 + 6), 1.1),
                Fill((uint)(0x24 + Random(i * 11 + 7) * 0x34) << 24 | 0xdce8f0));
        }
    }

    // A fir in silhouette: three tiers, each wider than the one above.
    private static void Fir(Path path, double x, double foot, double height, double reach)
    {
        const int tiers = 3;
        path.moveTo(x - reach, foot);
        for (int i = 0; i < tiers; i++)
        {
            double above = foot - height * (i + 1.0) / tiers * .86;
            path.lineTo(x - reach * (1 - .78 * (i + 1.0) / tiers) * .5, above);
            if (i < tiers - 1) path.lineTo(x - reach * (1 - .78 * (i + 1.0) / tiers), above + height * .04);
        }
        path.lineTo(x, foot - height);
        for (int i = tiers - 1; i >= 0; i--)
        {
            double above = foot - height * (i + 1.0) / tiers * .86;
            if (i < tiers - 1) path.lineTo(x + reach * (1 - .78 * (i + 1.0) / tiers), above + height * .04);
            path.lineTo(x + reach * (1 - .78 * (i + 1.0) / tiers) * .5, above);
        }
        path.lineTo(x + reach, foot);
        path.close();
    }

    public override bool shouldRepaint(CustomPainter oldDelegate) =>
        oldDelegate is not ForestPainter old || old.Key != Key;

    private (SceneLayout, IceController?) Key => (layout, live);
}
