using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Ui;
using Path = Doroti.Ui.Path;
using Image = Doroti.Ui.Image;
using static System.Math;

namespace DorotiGemApp;

internal abstract class Illustration : CustomPainter
{
    public const uint Stock = 0xfff5eedf;

    protected static Paint Ink(uint value, double line = 0) => new()
    {
        color = new Color(value), strokeWidth = line,
        style = line > 0 ? PaintingStyle.stroke : PaintingStyle.fill
    };

    // Blurs are laid in screen space. A mask filter under a perspective
    // transform is not softened by every backend.
    protected static Paint Soft(uint value, double sigma) => new()
    {
        color = new Color(value), maskFilter = MaskFilter.blur(BlurStyle.normal, sigma)
    };

    protected static Path Outline(params Offset[] points)
    {
        var path = new Path();
        path.moveTo(points[0].dx, points[0].dy);
        for (int i = 1; i < points.Length; i++) path.lineTo(points[i].dx, points[i].dy);
        path.close();
        return path;
    }

    protected static uint Shade(uint color, double light, uint alpha = 255)
    {
        uint Channel(int shift) => (uint)Clamp(((color >> shift) & 255) * light, 0, 255);
        return alpha << 24 | Channel(16) << 16 | Channel(8) << 8 | Channel(0);
    }

    // How brightly the lamp falls on a surface, relative to a level sheet.
    protected static double Lit(Offset beam, double nx, double ny, double nz)
    {
        double level = Cos(Stone.Elevation), high = Sin(Stone.Elevation);
        return (-beam.dx * level * nx - beam.dy * level * ny + high * nz) / Sqrt(nx * nx + ny * ny + nz * nz) / high;
    }

    protected static double Noise(int seed) => Abs(Sin(seed * 13.857 + 42.18) * 15817.4) % 1;
    public override bool? hitTest(Offset position) => false;
    public override bool shouldRepaint(CustomPainter oldDelegate) => true;
}

// Everything that stays put between page turns: the desk, the lamp's pool of
// light, the solid of the book and the shadow it casts.
internal sealed class Desk(BookView view, Offset beam, bool curved, Image? baked = null) : Illustration
{
    public override void paint(Canvas c, Size size)
    {
        if (baked == null) Draw(c, size, view, beam, curved);
        else c.drawImageRect(baked, Rect.fromLTWH(0, 0, baked.width, baked.height),
            Rect.fromLTWH(0, 0, size.width, size.height), new Paint { filterQuality = FilterQuality.low });
    }

    public override bool shouldRepaint(CustomPainter oldDelegate) =>
        oldDelegate is not Desk old || old.Key != Key;

    private (BookView, Offset, bool, Image?) Key => (view, beam, curved, baked);

    public static void Draw(Canvas c, Size size, BookView v, Offset beam, bool curved)
    {
        double w = size.width, h = size.height, span = Max(w, h), floor = -BookView.Thick;
        var screen = Rect.fromLTWH(0, 0, w, h);
        var middle = v.Project(new Offset(v.W / 2, v.H / 2));
        c.save();
        c.clipRect(screen);
        c.drawRect(screen, Ink(0xff21160f));

        // Quarter-sawn walnut: long straight figure running left to right.
        double x0 = -1.3 * span, x1 = v.W + 1.3 * span, y0 = -1.1 * span, y1 = v.H + 1.1 * span;
        for (int i = 0; i < 30; i++)
        {
            double y = y0 + (y1 - y0) * Noise(i * 5 + 3), breadth = 12 + 54 * Noise(i * 9 + 1);
            bool pale = i % 3 == 0;
            c.drawPath(Outline(v.Project(x0, y, floor), v.Project(x1, y, floor),
                v.Project(x1, y + breadth, floor), v.Project(x0, y + breadth, floor)),
                Soft(pale ? 0x0ea8754au : 0x2c090403u, 4 + breadth * .14));
        }
        c.save();
        c.transform(v.Level(floor).storage);
        for (int i = 0; i < 300; i++)
        {
            double y = y0 + (y1 - y0) * ((i + Noise(i * 3)) / 300);
            double sway = 5 * Sin(y * .013) + 2.2 * Sin(y * .071 + 1);
            double a = x0 + Noise(7 * i) * span * .9, length = span * (.5 + 2.4 * Noise(11 * i + 5));
            var grain = new Path();
            grain.moveTo(a, y);
            grain.cubicTo(a + .3 * length, y + sway, a + .62 * length, y - sway * .8, a + length, y + sway * .3);
            bool pale = i % 4 == 1;
            c.drawPath(grain, Ink(pale ? 0x1cd9a878u : 0x42070302u, .35 + 1.25 * Noise(i)));
        }
        c.restore();

        // The lamp stands off to one side, so the far corners fall away.
        var lamp = middle - beam * (.34 * span);
        c.drawRect(screen, new Paint { shader = Gradient.radial(lamp, span * .78,
            [new(0x52ffd9a6), new(0x26f2bd85), new(0x00f2bd85)], [0, .42, 1]) });
        c.drawRect(screen, new Paint { shader = Gradient.radial(middle - beam * (.08 * span), span * .86,
            [new(0x00000000), new(0x30000000), new(0xb4050302)], [.34, .66, 1]) });

        // The boards, and the shadow they and the leaves throw across the desk.
        double o = BookView.Overhang, reach = BookView.Fan + o;
        double left = v.Wide ? -reach : -o, right = v.W + (v.Wide ? reach : o);
        double far = v.Wide ? -o : -reach, near = v.H + (v.Wide ? o : reach);
        Path Cast(double grow, double throwBy)
        {
            var t = beam * throwBy;
            return Outline(v.Project(left - grow + t.dx, far - grow + t.dy, floor), v.Project(right + grow + t.dx, far - grow + t.dy, floor),
                v.Project(right + grow + t.dx, near + grow + t.dy, floor), v.Project(left - grow + t.dx, near + grow + t.dy, floor));
        }
        c.drawPath(Cast(16, BookView.Thick * 1.25), Soft(0x66000000, 30));
        c.drawPath(Cast(1, BookView.Thick * .9), Soft(0x92000000, 11));
        c.drawPath(Cast(1, 5), Soft(0xc0000000, 3));

        double board = floor + BookView.Board;
        c.drawPath(Outline(v.Project(left, near, board), v.Project(right, near, board),
            v.Project(right, near, floor), v.Project(left, near, floor)), Ink(0xff0a130f));
        c.drawPath(Outline(v.Project(right, far, board), v.Project(right, near, board),
            v.Project(right, near, floor), v.Project(right, far, floor)), Ink(0xff0d1813));
        c.save();
        c.transform(v.Level(board).storage);
        var cloth = RRect.fromRectAndRadius(Rect.fromLTRB(left, far, right, near), Radius.circular(5));
        c.drawRRect(cloth, new Paint { shader = Gradient.linear(new Offset(0, 0) - beam * v.W, new Offset(v.W, v.H) + beam * v.W,
            [new(0xff2c4438), new(0xff15231c)]) });
        c.drawRRect(cloth.deflate(.6), Ink(0x55a9c2ad, .7));
        c.restore();
        Leaves(c, v, beam, board, curved);
        c.restore();
    }

    // The block of leaves. Its fore-edges fan outwards, and the edge facing the
    // reader shows the pages arching up to the spine and falling into the fold.
    private static void Leaves(Canvas c, BookView v, Offset beam, double board, bool curved)
    {
        double length = 2 * v.Leaf, fan = BookView.Fan, across = v.Across;
        const uint edge = 0xffe6dcc5;
        const int sheets = 13;

        // Contact shade where the block meets the board.
        c.drawPath(Outline(v.Solid(-fan, 0, board), v.Solid(length + fan, 0, board),
            v.Solid(length + fan + 2, across + 4, board), v.Solid(-fan, across + 4, board)), Soft(0xa0000000, 2.5));

        void Slope(double from, double to)
        {
            // Normal of the fanned face, in book space.
            double rise = -board, run = to - from;
            double light = v.Wide ? Lit(beam, Sign(run) * rise, 0, fan) : Lit(beam, 0, Sign(run) * rise, fan);
            light = .42 + .62 * Clamp(light, 0, 1.25);
            var a0 = v.Solid(from, 0, 0); var b0 = v.Solid(from, across, 0);
            var a1 = v.Solid(to, 0, board); var b1 = v.Solid(to, across, board);
            c.drawPath(Outline(a0, b0, b1, a1), new Paint { shader = Gradient.linear((a0 + b0) * .5, (a1 + b1) * .5,
                [new(Shade(edge, light)), new(Shade(edge, light * .7))]) });
            for (int i = 1; i < sheets; i++)
            {
                double t = (i + .4 * Noise(i * 7)) / sheets;
                c.drawLine(a0.LerpTo(a1, t), b0.LerpTo(b1, t), Ink(i % 2 == 0 ? 0x3a3a2a1au : 0x2cfff6dfu, .6));
            }
            c.drawLine(a0, b0, Ink(0x90fffaf0, .8));
        }
        Slope(0, -fan);
        Slope(length, length + fan);

        // The edge that faces the reader follows the arch of the pages.
        var steps = new List<double> { -fan, 0 };
        for (int i = 1; i < 40; i++) steps.Add(length * i / 40);
        for (int i = -12; i <= 12; i++) steps.Add(v.Leaf + v.Gutter * i / 6);
        steps.Add(length);
        steps.Add(length + fan);
        steps.Sort();
        double Top(double a) => a < 0 ? board * -a / fan : a > length ? board * (a - length) / fan : curved ? v.Profile(a) : v.Hinged(a);
        double facing = v.Wide ? Lit(beam, 0, 1, 0) : Lit(beam, 1, 0, 0);
        double tone = .5 + .5 * Clamp(facing, 0, 1);
        Offset At(double a, double t) => v.Solid(a, across, Top(a) + (board - Top(a)) * t);
        var face = new Path();
        var first = At(steps[0], 0);
        face.moveTo(first.dx, first.dy);
        foreach (var a in steps) { var p = At(a, 0); face.lineTo(p.dx, p.dy); }
        for (int i = steps.Count - 1; i >= 0; i--) { var p = At(steps[i], 1); face.lineTo(p.dx, p.dy); }
        face.close();
        c.drawPath(face, new Paint { shader = Gradient.linear(At(v.Leaf * .5, 0), At(v.Leaf * .5, 1),
            [new(Shade(edge, tone)), new(Shade(edge, tone * .62))]) });
        for (int i = 1; i < sheets; i++)
        {
            double t = (i + .4 * Noise(i * 5)) / sheets;
            var line = new Path();
            for (int k = 0; k < steps.Count; k++)
            {
                var p = At(steps[k], t);
                if (k == 0) line.moveTo(p.dx, p.dy); else line.lineTo(p.dx, p.dy);
            }
            c.drawPath(line, Ink(i % 2 == 0 ? 0x40382818u : 0x26fff6dfu, .6));
        }
        // The fold itself is a dark seam.
        var seam = new Path();
        var s0 = At(v.Leaf, 0); var s1 = At(v.Leaf, 1);
        seam.moveTo(s0.dx, s0.dy);
        seam.lineTo(s1.dx, s1.dy);
        var haze = Soft(0xb0100905, 2.2);
        haze.style = PaintingStyle.stroke;
        haze.strokeWidth = 5;
        c.drawPath(seam, haze);
        c.drawPath(seam, Ink(0xc0100905, 1));
    }
}

// The fold between the two pages, drawn over their inner edges.
internal sealed class Fold(BookView view, Offset beam) : Illustration
{
    public override bool shouldRepaint(CustomPainter oldDelegate) =>
        oldDelegate is not Fold old || old.Key != Key;

    private (BookView, Offset) Key => (view, beam);

    public override void paint(Canvas c, Size size)
    {
        double g = view.Gutter + .5, rim = view.Hinged(view.Leaf + g), across = view.Across;
        foreach (int side in new[] { -1, 1 })
        {
            // The slope turned to the lamp keeps its light almost to the bottom.
            double toward = side * (view.Wide ? beam.dx : beam.dy);
            double lip = 1 - Sheet.Dusk(toward) / 255.0 * .78;
            double fall = .5 + .2 * toward;
            // Shade each slope in its own plane, so the gradient runs across the
            // fold however the camera foreshortens it: x from rim to seam, y along the spine.
            double ax = -side * g, az = BookView.Valley - rim;
            var slope = view.Wide
                ? new Matrix4([ax, 0, az, 0, 0, across, 0, 0, 0, 0, 1, 0, view.Leaf + side * g, 0, rim, 1])
                : new Matrix4([0, ax, az, 0, across, 0, 0, 0, 0, 0, 1, 0, 0, view.Leaf + side * g, rim, 1]);
            var m = view.Camera.clone();
            m.multiply(slope);
            c.save();
            c.transform(m.storage);
            c.drawRect(Rect.fromLTWH(0, 0, 1, 1), new Paint { shader = Gradient.linear(Offset.zero, new Offset(1, 0),
                [new(Shade(Stock, lip)), new(Shade(Stock, lip * (.8 + .2 * fall))),
                    new(Shade(Stock, lip * (.62 + .2 * fall))), new(Shade(Stock, lip * (.46 + .2 * fall)))],
                [0, .45, .85, 1]) });
            c.restore();
        }
        var seam0 = view.Solid(view.Leaf, 0, BookView.Valley); var seam1 = view.Solid(view.Leaf, across, BookView.Valley);
        c.drawLine(seam0, seam1, Ink(0x90140c06, 1.2));
    }
}

// Leaves give up the strip that falls into the fold.
internal sealed class LeafClip(int side, bool wide, double gutter) : CustomClipper<Rect>
{
    public override Rect getClip(Size size) => wide
        ? Rect.fromLTRB(side > 0 ? gutter : 0, 0, size.width - (side > 0 ? 0 : gutter), size.height)
        : Rect.fromLTRB(0, side > 0 ? gutter : 0, size.width, size.height - (side > 0 ? 0 : gutter));

    public override bool shouldReclip(CustomClipper<Rect> oldClipper) => true;
}

// The face of one leaf: ivory stock, the lamp's gradient, the shade gathering
// towards the fold, and the printer's rule under the running head.
internal sealed class Sheet(bool wide, int side, double lift, double top, bool small, Offset beam, double gutter, bool plain) : Illustration
{
    public override bool shouldRepaint(CustomPainter oldDelegate) =>
        oldDelegate is not Sheet old || old.Key != Key;

    private (bool, int, double, double, bool, Offset, double, bool) Key => (wide, side, lift, top, small, beam, gutter, plain);

    // Shade at the lip of the fold, as an alpha of dark ink.
    public static uint Dusk(double toward) => (uint)Clamp(34 - 20 * toward, 10, 60);

    public override void paint(Canvas c, Size size)
    {
        double w = size.width, h = size.height, run = wide ? w : h;
        var page = Rect.fromLTWH(0, 0, w, h);
        Offset far = wide ? new(w, 0) : new(0, h);
        Offset spine = side > 0 ? Offset.zero : far, edge = side > 0 ? far : Offset.zero;
        double toward = side * (wide ? beam.dx : beam.dy), rim = gutter / run;
        c.drawRect(page, Ink(Stock));
        // Laid over the arch by the shader, a page takes its shading there.
        if (!plain) Shading(c, page, spine, edge, toward, rim, w, h);
        if (small) return;
        var rule = Ink(0xb08b7655, .6);
        double y = top + 23, half = Min(w * .19, 74);
        c.drawLine(new(w / 2 - half, y), new(w / 2 - 9, y), rule);
        c.drawLine(new(w / 2 + 9, y), new(w / 2 + half, y), rule);
        c.drawPath(Outline(new(w / 2 - 4, y), new(w / 2, y - 2.6), new(w / 2 + 4, y), new(w / 2, y + 2.6)), Ink(0xc08b7655));
    }

    private void Shading(Canvas c, Rect page, Offset spine, Offset edge, double toward, double rim, double w, double h)
    {
        // Lamp light thins out across the spread.
        c.drawRect(page, new Paint { shader = Gradient.linear(new Offset(w, h) * .5 - beam * (w + h) * .5,
            new Offset(w, h) * .5 + beam * (w + h) * .5, [new(0x12fffdf6), new(0x00d9c4a0), new(0x2cb89b74)], [0, .45, 1]) });
        // The page turned from the lamp is the darker one, most of all near the fold.
        uint deep = Dusk(toward);
        c.drawRect(page, new Paint { shader = Gradient.linear(spine, edge,
            [new(deep << 24 | 0x33210f), new(deep << 24 | 0x33210f), new(deep / 3 << 24 | 0x4a3320), new(0x08503826), new(0x00503826)],
            [0, rim, rim + .06, rim + .2, rim + .42]) });
        if (toward > 0)
            c.drawRect(page, new Paint { shader = Gradient.linear(spine, edge,
                [new(0x00fffaf0), new((uint)(40 * toward) << 24 | 0xfffaf0), new(0x00fffaf0)], [rim, rim + .08, rim + .3]) });
        c.drawRect(page, new Paint { shader = Gradient.linear(edge, spine,
            [new(0x226b5236), new(0x006b5236)], [0, .04]) });
        if (lift > 0) c.drawRect(page, Ink((uint)(96 * lift) << 24 | 0x1d130b));
    }
}

// Optical plates between the field notes and the controls. The final one
// leaves a clear centre for the real stone and the ink samples beneath it.
internal sealed class Plate(int index, bool specimen) : Illustration
{
    public override void paint(Canvas c, Size size)
    {
        var center = new Offset(size.width * .5, size.height * BookView.PlateCenter);
        double radius = Min(size.width * .33, size.height * (size.height < 360 ? .315 : .23));
        var fine = Ink(0x99785434, .75);
        var ink = Ink(0xff80452c, 1.1);
        Offset At(double t, double r) => center + new Offset(Cos(t * Tau), Sin(t * Tau)) * (r * radius);
        c.drawCircle(center, radius, ink);
        c.drawCircle(center, radius * .965, fine);
        c.drawCircle(center, radius * .805, fine);
        for (int i = 0; i < 96; i++)
        {
            double a = i / 96.0;
            c.drawLine(At(a, .965), At(a, i % 4 == 0 ? .865 : .925), i % 12 == 0 ? ink : fine);
            if (i % 24 == 0)
            {
                c.drawLine(At(a, .72), At(a, 1.18), fine);
                c.drawPath(Outline(At(a, 1.22), At(a - .004, 1.15), At(a, 1.09), At(a + .004, 1.15)), Ink(0xff80452c));
            }
        }
        if (specimen) return;
        int facets = 6 + 2 * index;
        for (int i = 0; i < facets; i++)
        {
            double a = (double)i / facets, b = (i + 1.0) / facets;
            var table = At((a + b) / 2, .42);
            c.drawPath(Outline(At(a, .805), At(b, .805), table), ink);
            c.drawLine(table, At((a + b) / 2 + 1.0 / facets, .42), fine);
            c.drawLine(At(a, .805), At(a + .5, .805), fine);
        }
    }
}

// A lifted leaf darkens the pages on both sides of it.
internal sealed class LeafShadow(BookView view, Offset beam, double reach, double height) : Illustration
{
    public override void paint(Canvas c, Size size)
    {
        c.save();
        c.clipPath(Outline(view.Solid(0, 0, 0), view.Solid(2 * view.Leaf, 0, 0),
            view.Solid(2 * view.Leaf, view.Across, 0), view.Solid(0, view.Across, 0)));
        // The footprint under the leaf, pushed along the beam by its height.
        var push = beam * (height * view.Leaf * .55);
        Path Under(double scale)
        {
            var t = push * scale;
            var a = view.Point(view.Leaf, -40) + t;
            var b = view.Point(view.Leaf + reach, view.Across + 40) + t;
            return Outline(view.Project(a), view.Project(new Offset(b.dx, a.dy)), view.Project(b), view.Project(new Offset(a.dx, b.dy)));
        }
        uint alpha = (uint)(70 * Sqrt(height) + 26);
        c.drawPath(Under(.25), Soft(alpha << 24 | 0x1a100a, 5 + 16 * height));
        c.drawPath(Under(1), Soft((uint)(54 * height) << 24 | 0x1a100a, 12 + 22 * height));
        c.restore();
    }
}

// Paints its child where it lies, flat, and answers pointers and semantics as
// if it had been laid over the book. The page shader does the visible bending.
internal sealed class Ghost(Matrix4 transform, Widget child) : SingleChildRenderObjectWidget(child: child)
{
    public override RenderObject createRenderObject(BuildContext context) => new Box(transform);
    public override void updateRenderObject(BuildContext context, RenderObject renderObject) =>
        ((Box)renderObject).Lay(transform);

    private sealed class Box(Matrix4 transform) : RenderProxyBox
    {
        private Matrix4 placed = transform;

        public void Lay(Matrix4 next)
        {
            placed = next;
            markNeedsSemanticsUpdate();
        }

        public override bool hitTest(BoxHitTestResult result, Offset position) => hitTestChildren(result, position);

        public override bool hitTestChildren(BoxHitTestResult result, Offset position) =>
            result.addWithPaintTransform(transform: placed, position: position,
                hitTest: (inner, at) => base.hitTestChildren(inner, at));

        public override void applyPaintTransform(RenderObject child, Matrix4 transform) => transform.multiply(placed);
    }
}
