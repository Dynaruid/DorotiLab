using Doroti.Framework.Rendering;
using Doroti.Ui;
using Path = Doroti.Ui.Path;
using static System.Math;

namespace DorotiIceApp;

// A tiny aquarium drawn in logical pixels. Only the eyes, pose and bubbles change.
internal sealed class PondPainter(Pip pip) : CustomPainter(repaint: pip)
{
    private static Paint Fill(uint color) => new() { color = new Color(color) };
    private static Paint Pen(uint color, double width) => new()
    {
        color = new Color(color), style = PaintingStyle.stroke, strokeWidth = width,
        strokeCap = StrokeCap.round, strokeJoin = StrokeJoin.round
    };

    public override void paint(Canvas canvas, Size size)
    {
        double w = size.width, h = size.height;
        var center = new Offset(w * .5, h * .525);
        canvas.drawRect(Rect.fromLTWH(0, 0, w, h), new Paint
        {
            shader = Gradient.radial(center, Max(w, h) * .72,
                [new Color(0xff137e91), new Color(0xff065368), new Color(0xff032538), new Color(0xff021627)],
                [0, .36, .76, 1])
        });
        // Slanted shafts from the surface.
        for (int i = 0; i < 9; i++)
        {
            double x = w * (i * .17 - .04);
            var ray = new Path();
            ray.moveTo(x, 0);
            ray.lineTo(x + w * (.018 + .06 * Abs(Sin(i * 9))), 0);
            ray.lineTo(x - .15 * h, h * .84);
            ray.lineTo(x - .33 * h, h * .84);
            ray.close();
            canvas.drawPath(ray, new Paint
            {
                shader = Gradient.linear(Offset.zero, new Offset(0, h * .74), [new Color(0x1a97ffee), new Color(0x0097ffee)])
            });
        }
        for (int i = 1; i <= 65; i++)
        {
            double x = (i * .61803 % 1) * w;
            double y = (1 + i * .3471 - pip.Flow * (1 + i % 2)) % 1 * h;
            double r = 1 + i % 5;
            var p = new Offset(x, y);
            if (i % 3 == 0)
            {
                canvas.drawCircle(p, r * 1.45, Pen(0x579dfbea, 1.1));
                canvas.drawCircle(new Offset(x - r * .5, y - r * .72), r * .32, Fill(0x9bceffff));
            }
            else canvas.drawCircle(p, r * .41, Fill(0x5081ebf7));
        }

        for (int side = 0; side < 2; side++)
        {
            canvas.save();
            if (side == 1) { canvas.translate(w, 0); canvas.scale(-1, 1); }
            for (int i = 0; i < 12; i++)
            {
                double x = i * w / 32;
                double len = h * (.54 - i * .034) * (.76 + .21 * Sin(5 * i + side));
                var leaf = new Path();
                leaf.moveTo(x, h);
                leaf.cubicTo(x + 46, h - len * .43, x - 32, h - len * .66, x + 15, h - len);
                leaf.cubicTo(x - 2, h - len * .6, x + 69, h - len * .45, x + 34, h);
                leaf.close();
                canvas.drawPath(leaf, Fill(i % 2 == 0 ? 0x68002133u : 0x73043547u));
            }
            canvas.restore();
        }

        canvas.save();
        canvas.translate(center.dx, center.dy + Sin(pip.Flow * PI * 2) * 6);
        canvas.scale(Min(1.27, Min(w / 400, h / 535)));
        canvas.rotate(-.07 + pip.Puff * .12);
        DrawPip(canvas);
        canvas.restore();
    }

    private void DrawPip(Canvas c)
    {
        double f = pip.Puff;
        c.scale(1 + .19 * f, 1 + .40 * f);
        void Oval(double x, double y, double rx, double ry, Paint paint) =>
            c.drawOval(Rect.fromLTWH(x - rx, y - ry, rx * 2, ry * 2), paint);

        // Two translucent flippers with orange ribs.
        for (int sign = -1; sign <= 1; sign += 2)
        {
            c.save();
            c.scale(sign, 1);
            c.translate(79, 13);
            c.rotate(-.48 + .94 * f + .16 * Sin(pip.Flow * 4 * PI));
            var fin = new Path();
            fin.moveTo(0, 0);
            fin.cubicTo(55, -54, 82, -25, 61, 6);
            fin.cubicTo(52, 29, 30, 32, 0, 0);
            c.drawPath(fin, Fill(0xffff8b37));
            for (int i = 0; i < 4; i++)
                c.drawLine(new Offset(12, 0), new Offset(52 - i * 3, -19 + 11 * i), Pen(0xfff55a2d, 3));
            c.restore();
        }

        for (int i = 0; i < 22; i++)
        {
            c.save();
            c.scale(1, .85);
            c.rotate(i * PI / 11);
            var spike = new Path();
            spike.moveTo(-11, -91);
            spike.lineTo(1, -110 - 18 * f - i % 3 * 2);
            spike.lineTo(11, -91);
            spike.close();
            c.drawPath(spike, Fill(i < 6 || i > 16 ? 0xffffb429u : 0xffffdf97u));
            c.restore();
        }
        Oval(0, 0, 104, 90, new Paint
        {
            shader = Gradient.radial(new Offset(-19, -44), 144,
                [new Color(0xffffef8d), new Color(0xffffc428), new Color(0xffff762a), new Color(0xffe64923)],
                [0, .46, .82, 1])
        });
        Oval(-3, 34, 90, 55, new Paint
        {
            shader = Gradient.linear(new Offset(0, 0), new Offset(0, 90),
                [new Color(0xfffff6cf), new Color(0xffffe7ae), new Color(0xffffbe71)])
        });
        foreach (var (x, y, r) in new (int, int, int)[] {
            (-75,-44,6),(-84,-25,3),(-57,-60,4),(-17,-69,6),(5,-61,3),(39,-68,5),
            (65,-54,4),(78,-40,7),(89,-19,4),(83,-2,3),(14,-76,3) })
            c.drawCircle(new Offset(x, y), r, Fill(0xb4de6725));

        for (int s = -1; s <= 1; s += 2)
        {
            double x = s * 39;
            Oval(s * 62, 21, 14, 8, Fill(0xfffb8761));
            double r = 27 + 4 * f;
            Oval(x, -11, r + 1.5, r + 2, Fill(0xffcf5926));
            Oval(x, -14, r, r, Fill(0xfffffef4));
            var pupil = new Offset(x - s * 4 + pip.Look.dx * 9, -13 + pip.Look.dy * 8);
            c.drawCircle(pupil, 17 - 7 * f, Fill(0xff092536));
            c.drawCircle(new Offset(pupil.dx - 4, pupil.dy - 6), 4.2, Fill(0xffffffff));
            c.drawCircle(new Offset(pupil.dx + 5, pupil.dy + 3), 1.7, Fill(0xffb6fffb));
        }
        Oval(0, 22, 10 + 2 * f, 6 + 10 * f, Fill(0xfff8864d));
        Oval(0, 22, 6 + 2 * f, 3 + 9 * f, Fill(0xff592e39));
        if (f > .5)
        {
            c.drawLine(new Offset(99, -66), new Offset(112, -90), Pen(0xffffe876, 8));
            c.drawCircle(new Offset(92, -54), 4.5, Fill(0xffffe876));
        }
    }

    public override bool shouldRepaint(CustomPainter oldDelegate) => oldDelegate is not PondPainter old || old.Fish != pip;
    private Pip Fish => pip;
}
