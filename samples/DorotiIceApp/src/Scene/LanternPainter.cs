using Doroti.Framework.Rendering;
using Doroti.Ui;
using Path = Doroti.Ui.Path;
using static System.Math;

namespace DorotiIceApp;

/// <summary>The still layers shown without WGSL, back to front: the sill, the light on the snow,
/// the lantern, its flame and reflections, and the snow ridge in front. Shapes repeat the numbers
/// of <c>vesper.wgsl</c> in lantern units; there is no curved refraction here.</summary>
internal sealed class LanternPainter(IceController ice, LanternPainter.Layer layer) : CustomPainter(ice.Frame)
{
    public enum Layer { Ground, Pool, Lantern, Flame, Sill }

    private static Paint Fill(uint color) => new() { color = new Color(color) };
    private static Paint Stroke(uint color, double width) => new()
    {
        color = new Color(color), style = PaintingStyle.stroke, strokeWidth = width, strokeCap = StrokeCap.round,
        strokeJoin = StrokeJoin.round
    };
    private static Rect Box(double x, double y, double halfWidth, double halfHeight) =>
        Rect.fromLTRB(x - halfWidth, y - halfHeight, x + halfWidth, y + halfHeight);
    private static double Smooth(double a, double b, double x)
    {
        double t = Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static double GlobeRadius(double y)
    {
        double t = Clamp((y + .22) / .8, -1, 1);
        return (t < 0 ? .37 : .43) + (.66 - (t < 0 ? .37 : .43)) * Pow(1 - t * t, .42);
    }

    public override void paint(Canvas canvas, Size size)
    {
        var layout = ice.Layout;
        double u = layout.Unit, light = ice.Light;
        var shift = layout.Shift(ice.View, layer == Layer.Sill ? layout.SillShift : layout.LanternShift);
        canvas.save();
        canvas.clipRect(Rect.fromLTWH(0, 0, size.width, size.height));
        canvas.translate(layout.Wick.X + shift.X, layout.Wick.Y + shift.Y);
        canvas.scale(u, u);
        // Everything below is in lantern units. The visible window in those units:
        double left = -(layout.Wick.X + 40) / u, right = (size.width - layout.Wick.X + 40) / u;
        double bottom = (size.height - layout.Wick.Y + 40) / u;
        switch (layer)
        {
            case Layer.Ground: Ground(canvas, left, right, bottom); break;
            case Layer.Pool: if (light > 0) Pool(canvas, left, right, bottom, light); break;
            case Layer.Lantern: Lantern(canvas, 1 / u); break;
            case Layer.Flame: if (light > 0) Flame(canvas, light); break;
            default: Sill(canvas, left, right, bottom, light); break;
        }
        canvas.restore();
    }

    private static Path Surface(double left, double right, double bottom, Func<double, double> edge)
    {
        var path = new Path();
        path.moveTo(left, bottom);
        for (double x = left; x <= right + .05; x += .05) path.lineTo(x, edge(x));
        path.lineTo(right, bottom);
        path.close();
        return path;
    }

    private static double Back(double x) => 1.22 - .035 * x + .03 * Sin(x * 1.3 + .7);
    private static double Ridge(double x) => 1.37 - .24 * Smooth(.4, 3.6, -x) + .11 * Smooth(0, 3.2, x)
        + .045 * Sin(x * .9 + 1);

    // The sill behind and under the lantern, darker where the tank stands.
    private static void Ground(Canvas canvas, double left, double right, double bottom)
    {
        canvas.drawPath(Surface(left, right, bottom, Back), Fill(0xff28323c));
        canvas.drawOval(Box(0, 1.47, 1.25, .13), new Paint
        {
            shader = Gradient.radial(new Offset(0, 1.47), 1.25, [new Color(0xb0070b10), new Color(0x00070b10)])
        });
    }

    private static void Lantern(Canvas canvas, double pixel)
    {
        // Glass: a faint cold tint, soot towards the top, one long reflection.
        var globe = new Path();
        globe.moveTo(-GlobeRadius(-1.02), -1.02);
        for (double y = -1.02; y <= .581; y += .04) globe.lineTo(GlobeRadius(y), y);
        for (double y = .58; y >= -1.021; y -= .04) globe.lineTo(-GlobeRadius(y), y);
        globe.close();
        canvas.drawPath(globe, new Paint
        {
            shader = Gradient.linear(new Offset(0, -1.02), new Offset(0, .58),
                [new Color(0x8c05080b), new Color(0x2a0a1118), new Color(0x180a1118)], [0, .45, 1])
        });
        canvas.drawPath(globe, Stroke(0x30a9c2dc, 1.4 * pixel));
        var streak = new Path();
        streak.moveTo(-.38, -.72);
        streak.quadraticBezierTo(-.5, -.2, -.38, .34);
        canvas.drawPath(streak, Stroke(0x3aa9c2dc, 2.2 * pixel));

        // Burner and wick inside the globe.
        var burner = new Path();
        burner.moveTo(-.13, .1);
        burner.lineTo(.13, .1);
        burner.lineTo(.31, .52);
        burner.lineTo(-.31, .52);
        burner.close();
        var metal = Fill(0xff07090c);
        canvas.drawPath(burner, metal);
        canvas.drawRect(Box(0, .5, .36, .1), metal);
        canvas.drawRect(Box(0, .06, .075, .065), Fill(0xff2a251d));

        // Hood, collar, tank, tubes, knob, bail and cross wire.
        var hood = new Path();
        hood.moveTo(-.29, -1.36);
        hood.lineTo(.29, -1.36);
        hood.lineTo(.41, -1.02);
        hood.lineTo(-.41, -1.02);
        hood.close();
        canvas.drawPath(hood, metal);
        canvas.drawArc(Box(0, -1.43, .27, .2), PI, PI, true, metal);
        canvas.drawRRect(RRect.fromRectAndRadius(Box(0, -1.4, .47, .035), Radius.circular(.03)), metal);
        canvas.drawRRect(RRect.fromRectAndRadius(Box(0, .68, .47, .1), Radius.circular(.03)), metal);
        canvas.drawRRect(RRect.fromRectAndRadius(Box(0, .585, .53, .022), Radius.circular(.02)), metal);
        canvas.drawRRect(RRect.fromRectAndRadius(Box(0, 1.14, .98, .36), Radius.circular(.26)), metal);
        for (int side = -1; side <= 1; side += 2)
        {
            var tube = new Path();
            tube.moveTo(side * .99, 1.02);
            tube.lineTo(side * 1.05, -.92);
            tube.lineTo(side * .86, -1.26);
            tube.lineTo(side * .36, -1.33);
            canvas.drawPath(tube, Stroke(0xff07090c, .15));
            canvas.drawLine(new Offset(0, -.68), new Offset(side * 1.03, -.74), Stroke(0xff07090c, .022));
            // Snow on the shoulders of the tubes and the tank.
            canvas.drawLine(new Offset(side * .44, -1.41), new Offset(side * .84, -1.345), Stroke(0xff48586a, .045));
            canvas.drawLine(new Offset(side * .62, .775), new Offset(side * .86, .775), Stroke(0xff48586a, .04));
        }
        canvas.drawLine(new Offset(.47, .7), new Offset(.7, .7), Stroke(0xff07090c, .036));
        canvas.drawCircle(new Offset(.72, .7), .06, metal);
        canvas.drawArc(Box(0, -.86, 1.08, 1.5), PI, PI, false, Stroke(0xff07090c, .03));
        canvas.drawLine(new Offset(-.2, -1.47), new Offset(.2, -1.47), Stroke(0xff48586a, .05));
        // A cold worn edge along the left of the hood and tank.
        canvas.drawLine(new Offset(-.3, -1.35), new Offset(-.41, -1.03), Stroke(0x40a9c2dc, 1.2 * pixel));
        canvas.drawArc(Box(-.72, 1.04, .26, .26), PI, PI / 2, false, Stroke(0x38a9c2dc, 1.2 * pixel));
    }

    private static long Alpha(double value, double light) => (long)Round(255 * Clamp(value * light, 0, 1));
    private static Color Warm(double value, double light) => Color.fromARGB(Alpha(value, light), 255, 150, 50);

    // What the flame throws behind the lantern: a halo in the air and a pool on the snow.
    private static void Pool(Canvas canvas, double left, double right, double bottom, double light)
    {
        Color warm(double value) => Warm(value, light);
        canvas.drawRect(Rect.fromLTRB(left, -3.4, right, bottom), new Paint
        {
            shader = Gradient.radial(new Offset(0, -.2), 2.6, [warm(.22), warm(.07), warm(0)], [0, .35, 1])
        });
        canvas.save();
        canvas.clipPath(Surface(left, right, bottom, Back));
        canvas.translate(0, 1.44);
        canvas.scale(1, .3);
        canvas.drawCircle(Offset.zero, 2.6, new Paint
        {
            shader = Gradient.radial(Offset.zero, 2.6, [warm(.45), warm(.3), warm(.12), warm(0)], [.3, .5, .75, 1])
        });
        canvas.restore();
    }

    // The part of the lantern that exists only while it burns, faded as a whole by the light.
    private static void Flame(Canvas canvas, double light)
    {
        long alpha(double value) => Alpha(value, light);
        Color warm(double value) => Warm(value, light);
        // Brass edges nearest the flame, and its two reflections on the globe.
        canvas.drawLine(new Offset(-.5, .565), new Offset(.5, .565), Stroke(warm(.75).value, .016));
        canvas.drawLine(new Offset(-.38, -1.03), new Offset(.38, -1.03), Stroke(warm(.45).value, .014));
        canvas.drawLine(new Offset(-.29, .5), new Offset(-.14, .12), Stroke(warm(.5).value, .012));
        canvas.drawLine(new Offset(.29, .5), new Offset(.14, .12), Stroke(warm(.5).value, .012));
        foreach (double x in (double[])[-.39, .4])
            canvas.drawOval(Box(x, -.2, .028, .3), new Paint
            {
                shader = Gradient.radial(new Offset(x, -.2), .3, [warm(.55), warm(0)])
            });
        // The flame: rooted on the wick and narrowing upwards.
        double reach = .13 + .44 * light, half = .1 * (.5 + .5 * light);
        var flame = new Path();
        flame.moveTo(0, .03);
        flame.cubicTo(-half * 1.7, -.1 * reach, -half * 1.2, -.62 * reach, 0, .02 - reach);
        flame.cubicTo(half * 1.2, -.62 * reach, half * 1.7, -.1 * reach, 0, .03);
        canvas.drawPath(flame, new Paint
        {
            shader = Gradient.linear(new Offset(0, .03), new Offset(0, .02 - reach),
                [Color.fromARGB(alpha(1), 60, 90, 220), Color.fromARGB(alpha(1), 255, 226, 150),
                    Color.fromARGB(alpha(1), 255, 170, 60), Color.fromARGB(alpha(.9), 255, 120, 30)], [0, .22, .7, 1])
        });
    }

    private static void Sill(Canvas canvas, double left, double right, double bottom, double light)
    {
        canvas.drawPath(Surface(left, right, bottom, Ridge), new Paint
        {
            shader = Gradient.linear(new Offset(0, 1.2), new Offset(0, 2.2),
                [new Color(0xff3c4a58), new Color(0xff2a3541), new Color(0xff222c36)], [0, .25, 1])
        });
        if (light <= 0) return;
        canvas.drawPath(Surface(left, right, bottom, Ridge), new Paint
        {
            shader = Gradient.radial(new Offset(0, 1.3), 2.4,
                [Color.fromARGB((long)(150 * light), 255, 150, 50), Color.fromARGB(0, 255, 150, 50)])
        });
    }

    public override bool shouldRepaint(CustomPainter oldDelegate) =>
        oldDelegate is not LanternPainter old || old.Key != Key;

    private (IceController, Layer) Key => (ice, layer);
}
