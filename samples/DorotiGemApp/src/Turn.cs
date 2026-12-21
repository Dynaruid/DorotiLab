using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Ui;
using static System.Math;

namespace DorotiGemApp;

// One flat strip of the leaf being turned. Coordinates are those of the two
// faces laid side by side: the front at the origin, the back one leaf further on.
internal readonly record struct Strip(bool Back, Rect Clip, Rect Page, Matrix4 Place, double Depth,
    Offset From, Offset To, Color Near, Color Far, Offset Lamp0, Offset Lamp1, Color Lit0, Color Lit1);

internal sealed record Curl(IReadOnlyList<Strip> Strips, double Reach, double Height);

// The turning leaf follows the arch of the page it lifts from, straightens as
// it rises and settles into the arch of the page it covers. Each strip keeps
// its length, so the leaf lands exactly where the shader draws the next page.
internal static class Leafing
{
    public const double Gap = 8;
    private const int Count = 14;

    public static Curl Bend(BookView v, int turn, double t, Offset beam, bool studio)
    {
        double leaf = v.Leaf, w = v.Wide ? v.Leaf : v.W, h = v.Wide ? v.H : v.Leaf;
        var strips = new List<Strip>(Count);
        // The fold darkening belongs to a page lying in the gutter.
        double fold = Pow(1 - Sin(PI * t), 2);
        // The away term of the page shader, split off as its own gradient.
        var c = new Offset(v.W / 2, v.H / 2);
        double reachOut = Abs(beam.dx) * v.W / 2 + Abs(beam.dy) * v.H / 2;
        // The studio lights the whole spread alike.
        double k = studio ? 1 : 1 + .07 * reachOut / v.W;
        double u = 0, z = v.Profile(leaf), height = 0;
        var tilt = new double[Count];
        var lengths = new double[Count];
        for (int i = 0; i < Count; i++)
        {
            double s0 = leaf * Pow((double)i / Count, 1.7), s1 = leaf * Pow((double)(i + 1) / Count, 1.7);
            double du = s1 - s0, dz = v.Profile(leaf + s1) - v.Profile(leaf + s0);
            lengths[i] = Sqrt(du * du + dz * dz);
            double rest = Atan2(dz, du);
            // The free edge leads a little, as a page lifted by its edge does.
            double lead = t + .16 * ((s0 + s1) / 2 / leaf) * Sin(PI * t);
            tilt[i] = rest + lead * (PI - 2 * rest);
        }
        // Normals averaged at the joins shade the leaf smoothly across strips.
        double Joint(int j) => j == 0 ? tilt[0] : j == Count ? tilt[Count - 1] : (tilt[j - 1] + tilt[j]) / 2;
        for (int i = 0; i < Count; i++)
        {
            double s0 = leaf * Pow((double)i / Count, 1.7), s1 = leaf * Pow((double)(i + 1) / Count, 1.7);
            double du = s1 - s0, length = lengths[i], a = tilt[i];
            double u1 = u + length * Cos(a), z1 = z + length * Sin(a);
            // Which face the reader sees, from the outward normal of the front.
            double na = -turn * Sin(a), nz = Cos(a);
            var mid = Point(v, turn * (u + u1) / 2, (z + z1) / 2, h, w);
            var eye = v.Eye;
            double toward = v.Wide ? na * (eye.X - mid.X) + nz * (eye.Z - mid.Z) : na * (eye.Y - mid.Y) + nz * (eye.Z - mid.Z);
            bool back = toward < 0;
            int side = back ? -turn : turn;
            double angle = back ? PI - a : a, along = back ? -u : u;
            // Lay the strip of this face from s0 to s1 onto the segment just found.
            double x0 = side > 0 ? s0 : leaf - s0, x1 = side > 0 ? s1 : leaf - s1;
            var face = back ? new Offset(w + Gap, 0) : Offset.zero;
            var m = v.Camera.clone();
            if (v.Wide)
            {
                m.translate(leaf + side * along, 0, z);
                m.rotateY(-angle * side);
                m.multiply(Matrix4.diagonal3Values(length / du, 1, 1));
                m.translate(-x0 - face.dx, -face.dy);
            }
            else
            {
                m.translate(0, leaf + side * along, z);
                m.rotateX(angle * side);
                m.multiply(Matrix4.diagonal3Values(1, length / du, 1));
                m.translate(-face.dx, -x0 - face.dy);
            }
            // Neighbouring strips overlap with hard edges, so no seam shows
            // between them; only the outline of the page is antialiased.
            const double overlap = .6, open = 1e4;
            double lo = Min(x0, x1) - overlap, hi = Max(x0, x1) + overlap;
            var clip = (v.Wide ? Rect.fromLTRB(lo, -open, hi, h + open) : Rect.fromLTRB(-open, lo, w + open, hi)).shift(face);
            var page = Rect.fromLTWH(0, 0, w, h).shift(face);
            Offset At(double x) => (v.Wide ? new Offset(x, h / 2) : new Offset(w / 2, x)) + face;
            double j0 = back ? PI - Joint(i) : Joint(i), j1 = back ? PI - Joint(i + 1) : Joint(i + 1);
            // Lamp light across the spread, in the page's own coordinates.
            var origin = side > 0 ? v.Point(leaf, 0) : Offset.zero;
            var centre = c - origin + face;
            strips.Add(new(back, clip, page, m, v.Depth(mid.X, mid.Y, mid.Z), At(x0), At(x1),
                Tint(v, s0, -side * Sin(j0), Cos(j0), beam, fold, k, t, studio), Tint(v, s1, -side * Sin(j1), Cos(j1), beam, fold, k, t, studio),
                centre - beam * reachOut, centre + beam * reachOut, Gray(1), Gray((2 - k) / k)));
            u = u1;
            z = z1;
            height = Max(height, z1);
        }
        // Farther strips first: where the leaf curls over itself the near part wins.
        strips.Sort((p, q) => q.Depth.CompareTo(p.Depth));
        return new(strips, turn * u, Max(0, height) / leaf);
    }

    private static (double X, double Y, double Z) Point(BookView v, double along, double z, double h, double w) =>
        v.Wide ? (v.Leaf + along, h / 2, z) : (w / 2, v.Leaf + along, z);

    private static Color Gray(double value)
    {
        uint g = (uint)Clamp(Round(value * 255), 0, 255);
        return new(0xff000000 | g << 16 | g << 8 | g);
    }

    // The tone book.wgsl gives a page at this distance from the spine, as a
    // multiplier. The light that thins out across the spread is applied apart.
    private static Color Tint(BookView v, double s, double na, double nz, Offset beam, double fold, double k, double t, bool studio)
    {
        double d = Min(1, s / v.Leaf), level = Cos(Stone.Elevation), high = Sin(Stone.Elevation);
        double lamp = (v.Wide ? -beam.dx : -beam.dy) * level;
        double lit = Clamp((lamp * na + high * nz) / Sqrt(na * na + nz * nz) / high, 0, 1.35);
        double closed = (1 - .38 * Exp(-d / (BookView.Roll * 1.5))) * (1 - .07 * Exp(-d / .32));
        double seam = 1 - .5 * (1 - Smooth(0, 1.6, s));
        double edge = 1 - .05 * (1 - Smooth(0, .035, 1 - d));
        // A raised leaf also takes light back from the pages beneath it.
        double shut = (1 - fold * (1 - closed * seam)) * edge, raised = Sin(PI * t);
        var light = new System.Numerics.Vector3((float)Max(.37 + .62 * lit + .12 * raised, .37 + .3 * raised));
        if (studio)
        {
            // As the page shader has it: the facing page gives back some of the light.
            var whole = System.Numerics.Vector3.Lerp(Studio.Light(beam, 0, 0, 1),
                v.Wide ? Studio.Light(beam, na, 0, nz) : Studio.Light(beam, 0, na, nz), .7f);
            light = Studio.Adapted(System.Numerics.Vector3.Max(whole, System.Numerics.Vector3.Zero)) * (float)(.99 + .12 * raised);
        }
        double tone = Studio.Brightness(light) * shut, mix = Clamp(tone, 0, 1);
        uint Channel(double warm, float part) => (uint)Clamp(Round(part * shut * (warm + (1 - warm) * mix) * k * 255), 0, 255);
        return new(0xff000000 | Channel(.86, light.X) << 16 | Channel(.78, light.Y) << 8 | Channel(.70, light.Z));
    }

    private static double Smooth(double a, double b, double x)
    {
        double t = Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }
}

// Paints its child once per strip, each time through that strip's transform
// and clip, then multiplies in the strip's shading. The pages it bends hold no
// layers of their own, so they paint straight into the same canvas.
internal sealed class Bend(Curl curl, Widget child) : SingleChildRenderObjectWidget(child: child)
{
    public override RenderObject createRenderObject(BuildContext context) => new Box(curl);
    public override void updateRenderObject(BuildContext context, RenderObject renderObject) =>
        ((Box)renderObject).Set(curl);

    private sealed class Box(Curl curl) : RenderProxyBox
    {
        private Curl shape = curl;

        public void Set(Curl next)
        {
            shape = next;
            markNeedsPaint();
        }

        public override bool hitTest(BoxHitTestResult result, Offset position) => false;

        public override void paint(PaintingContext context, Offset offset)
        {
            // The child is a stack of the two faces. Paint only the face a strip
            // shows; the bend repaints on every change of the turn anyway.
            if (child == null) return;
            var faces = new List<RenderBox>(2);
            child.visitChildren(c => faces.Add((RenderBox)c));
            if (faces.Count != 2) return;
            foreach (var strip in shape.Strips)
            {
                // Each strip is shaded inside its own layer, which is then laid
                // down through the strip's clip. Where neighbours overlap, both
                // layers hold the same shaded pixels, so an antialiased clip
                // edge leaves no seam.
                var canvas = context.canvas;
                canvas.save();
                canvas.translate(offset.dx, offset.dy);
                canvas.transform(strip.Place.storage);
                canvas.clipRect(strip.Page);
                canvas.clipRect(strip.Clip);
                canvas.saveLayer(strip.Clip.intersect(strip.Page), new Paint());
                var face = faces[strip.Back ? 1 : 0];
                context.paintChild(face, ((BoxParentData)face.parentData!).offset);
                // Oversized: the layer bounds it, where its own edge would leave a pale rim.
                var area = strip.Clip.intersect(strip.Page).inflate(6);
                canvas.drawRect(area, new Paint
                {
                    blendMode = BlendMode.modulate,
                    shader = Gradient.linear(strip.From, strip.To, [strip.Near, strip.Far])
                });
                canvas.drawRect(area, new Paint
                {
                    blendMode = BlendMode.modulate,
                    shader = Gradient.linear(strip.Lamp0, strip.Lamp1, [strip.Lit0, strip.Lit1])
                });
                canvas.restore();
                canvas.restore();
            }
        }
    }
}
