using Doroti.Framework.Painting;
using Doroti.Ui;
using static System.Math;

namespace DorotiGemApp;

// Book coordinates start at the far left corner of the open pages, with x to
// the right, y towards the reader and z rising out of the paper. A positive
// side is the right-hand page in landscape and the lower page in portrait.
internal sealed class BookView
{
    // Height of the fore-edge above the desk, the cover board, and how far the
    // boards and the fanned leaves reach past the top sheet.
    public const double Thick = 38, Board = 4, Overhang = 8, Fan = 13;
    // An open book arches: each page climbs towards the spine, then drops into the fold.
    public const double Swell = 12, Valley = -8;
    // The reader sits below the book and a little to its right.
    private const double EyeX = .045, EyeY = .56, Lean = .045, Distance = 2.5;

    public readonly double Width, Height, W, H;
    public readonly bool Wide;
    public readonly Matrix4 Camera;
    public readonly Rect Table;
    // Where the reader's eye is, in book coordinates.
    public readonly (double X, double Y, double Z) Eye;
    private readonly Matrix4 inverse;
    public double Leaf => (Wide ? W : H) / 2;
    public double Across => Wide ? H : W;
    // Half-width of the fold, and the tilt that brings a page's outer edge down to rest.
    public double Gutter => Leaf * .052;
    public double Droop => Asin(Swell / Leaf);

    // Width of the fold as a share of the leaf, where the pages are drawn as one curved surface.
    public const double Roll = .07;

    // Height of the paper at a distance along the book, across both pages.
    // The shader that lays the pages over this arch uses the same formula.
    public double Profile(double axis)
    {
        double d = Min(1, Abs(axis - Leaf) / Leaf), e = Exp(-d / Roll);
        return Swell * (1 - d) * (1 - e) + Valley * e;
    }

    // The same arch built from two stiff leaves, for hosts without the shader.
    public double Hinged(double axis)
    {
        double d = Abs(axis - Leaf), rim = Swell * (1 - Gutter / Leaf);
        if (d >= Gutter) return Swell * Max(0, 1 - d / Leaf);
        return Valley + (rim - Valley) * Sin(d / Gutter * PI / 2);
    }

    public BookView(double width, double height)
    {
        Width = width;
        Height = height;
        Wide = width >= height;
        // Desk left visible around the projected cover, with room for the
        // title above and the hint and the near page edges below.
        double left = 40, top = Wide ? 58 : 52, right = 40, bottom = 62;
        double roomW = Max(60, width - left - right), roomH = Max(80, height - top - bottom);
        double aspect = Wide ? Clamp(roomH / roomW * 1.12, .60, .82) : Clamp(roomH / roomW * 1.1, 1.25, 2.2);
        // The projection is scale invariant, so one trial gives the fit.
        // The projection is nearly scale invariant; the fixed thickness needs a second pass.
        double scale = 1;
        for (int i = 0; i < 3; i++)
        {
            double w = 1000 * scale, h = 1000 * aspect * scale;
            var size = Bounds(Build(w, h, 0, 0), w, h);
            scale *= Min(roomW / size.width, roomH / size.height);
        }
        W = Max(100, 1000 * scale);
        H = Max(128, 1000 * aspect * scale);
        Camera = Build(W, H, 0, 0);
        var box = Bounds(Camera, W, H);
        Camera = Build(W, H, left + roomW / 2 - box.center.dx, top + roomH / 2 - box.center.dy);
        // Invert the homography of the paper plane only.
        var plane = Camera.clone();
        plane.storage[8] = plane.storage[9] = plane.storage[11] = 0;
        inverse = Matrix4.inverted(plane);
        double n = Sqrt(EyeX * EyeX + EyeY * EyeY + 1), reach = Distance * Max(W, H) / n;
        Eye = (W / 2 + EyeX * reach, H / 2 + EyeY * reach, reach);

        // Continue the four view rays from the paper to the tabletop.
        var eye = new Offset(Eye.X, Eye.Y);
        Offset DeskPoint(double x, double y) => eye.LerpTo(Paper(new(x, y)), 1 + Thick / Eye.Z);
        Offset[] corners = [DeskPoint(0, 0), DeskPoint(width, 0), DeskPoint(width, height), DeskPoint(0, height)];
        Table = Rect.fromLTRB(corners.Min(p => p.dx), corners.Min(p => p.dy),
            corners.Max(p => p.dx), corners.Max(p => p.dy)).inflate(2);
    }

    // Grows with distance from the eye.
    public double Depth(double x, double y, double z)
    {
        var s = Camera.storage;
        return s[3] * x + s[7] * y + s[11] * z + s[15];
    }

    private static Matrix4 Build(double w, double h, double cx, double cy)
    {
        double n = Sqrt(EyeX * EyeX + EyeY * EyeY + 1);
        double fx = -EyeX / n, fy = -EyeY / n, fz = -1 / n;
        // Screen-down is the page's y axis flattened onto the image plane.
        double dx = -fy * fx, dy = 1 - fy * fy, dz = -fy * fz;
        double dn = Sqrt(dx * dx + dy * dy + dz * dz);
        dx /= dn; dy /= dn; dz /= dn;
        // Screen-right is forward x down.
        double rx = fy * dz - fz * dy, ry = fz * dx - fx * dz, rz = fx * dy - fy * dx;
        double c = Cos(Lean), s = Sin(Lean);
        // A clockwise turn on screen: lines of text run slightly downhill.
        double ax = rx * c - dx * s, ay = ry * c - dy * s, az = rz * c - dz * s;
        double bx = dx * c + rx * s, by = dy * c + ry * s, bz = dz * c + rz * s;
        double d = Distance * Max(w, h);
        var m = Matrix4.translationValues(cx, cy, 0);
        m.multiply(new Matrix4([ax, bx, 0, fx / d, ay, by, 0, fy / d, az, bz, 1, fz / d, 0, 0, 0, 1]));
        m.translate(-w / 2, -h / 2);
        return m;
    }

    private static Rect Bounds(Matrix4 m, double w, double h)
    {
        double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
        bool wide = w >= h;
        double reach = Fan + Overhang;
        foreach (var z in new[] { Swell, -Thick })
            foreach (var x in new[] { -(wide ? reach : Overhang), w + (wide ? reach : Overhang) })
                foreach (var y in new[] { -(wide ? Overhang : reach), h + (wide ? Overhang : reach) })
                {
                    var p = Lift(m, x, y, z);
                    l = Min(l, p.dx); r = Max(r, p.dx); t = Min(t, p.dy); b = Max(b, p.dy);
                }
        return Rect.fromLTRB(l, t, r, b);
    }

    private static Offset Lift(Matrix4 m, double x, double y, double z)
    {
        var s = m.storage;
        double w = s[3] * x + s[7] * y + s[11] * z + s[15];
        return new((s[0] * x + s[4] * y + s[8] * z + s[12]) / w, (s[1] * x + s[5] * y + s[9] * z + s[13]) / w);
    }

    public Offset Project(Offset p) => Lift(Camera, p.dx, p.dy, 0);
    public Offset Project(double x, double y, double z) => Lift(Camera, x, y, z);
    // A point given along the book, across it, and above the resting fore-edge.
    public Offset Solid(double axis, double cross, double z) =>
        Wide ? Lift(Camera, axis, cross, z) : Lift(Camera, cross, axis, z);
    public Offset Paper(Offset p) => MatrixUtils.transformPoint(inverse, p);
    // The reader's line of sight through a screen point: where it meets the
    // paper, and how far it shifts across the book for each unit of height.
    public (Offset At, Offset Lean) Sight(Offset p)
    {
        var s = Camera.storage;
        Offset Level(double z)
        {
            double a = s[0] - p.dx * s[3], b = s[4] - p.dx * s[7], c = p.dx * (s[11] * z + s[15]) - s[8] * z - s[12];
            double d = s[1] - p.dy * s[3], e = s[5] - p.dy * s[7], f = p.dy * (s[11] * z + s[15]) - s[9] * z - s[13];
            double det = a * e - b * d;
            return new((c * e - b * f) / det, (a * f - c * d) / det);
        }
        var at = Level(0);
        return (at, Level(1) - at);
    }

    // Screen offset of one unit of height above the paper point under p.
    public Offset Rise(Offset p)
    {
        var q = Paper(p);
        return Lift(Camera, q.dx, q.dy, 1) - p;
    }

    // Rows of the matrix that takes a screen point to the book at one height.
    public float[] Unproject(double z)
    {
        var s = Camera.storage;
        double a = s[0], b = s[4], c = s[8] * z + s[12], d = s[1], e = s[5], f = s[9] * z + s[13],
            g = s[3], h = s[7], i = s[11] * z + s[15];
        double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        return [.. new[] { e * i - f * h, c * h - b * i, b * f - c * e, f * g - d * i, a * i - c * g, c * d - a * f,
            d * h - e * g, b * g - a * h, a * e - b * d }.Select(x => (float)(x / det))];
    }

    // Screen bounds of the two pages, with their arch.
    public Rect Pages
    {
        get
        {
            double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, b = double.MinValue;
            foreach (var z in new[] { Swell, Valley })
                foreach (var x in new[] { 0, W / 2, W })
                    foreach (var y in new[] { 0, H / 2, H })
                    {
                        var p = Lift(Camera, x, y, z);
                        l = Min(l, p.dx); r = Max(r, p.dx); t = Min(t, p.dy); b = Max(b, p.dy);
                    }
            return Rect.fromLTRB(l, t, r, b);
        }
    }

    public Matrix4 Level(double z)
    {
        var m = Camera.clone();
        m.translate(0.0, 0.0, z);
        return m;
    }

    public double Axis(Offset p) => Wide ? p.dx : p.dy;
    public double Cross(Offset p) => Wide ? p.dy : p.dx;
    public Offset Point(double axis, double cross) => Wide ? new(axis, cross) : new(cross, axis);
    public bool Inside(Offset p) => p.dx >= 0 && p.dx <= W && p.dy >= 0 && p.dy <= H;
    public Offset Start => Project(Point(Leaf * 1.52, Across * .56));
    public const double PlateCenter = .54;
    public Offset Specimen => Project(Wide ? new(Leaf * .5, H * PlateCenter) : new(W * .5, Leaf * PlateCenter));
    public Offset Relocate(BookView old, Offset center)
    {
        var p = old.Paper(center);
        if (!old.Inside(p)) return new(center.dx / old.Width * Width, center.dy / old.Height * Height);
        int side = old.Axis(p) >= old.Leaf ? 1 : 0;
        double x = old.Wide ? p.dx / old.Leaf - side : p.dx / old.W;
        double y = old.Wide ? p.dy / old.H : p.dy / old.Leaf - side;
        return Project(Wide ? new((side + x) * Leaf, y * H) : new(x * W, (side + y) * Leaf));
    }

    public Matrix4 LeafTransform(int side, double angle)
    {
        // The hinge rides on the swell. A resting leaf hangs a little below level
        // and a turned one comes to rest the same way on the other side.
        double turn = angle * (1 + 2 * Droop / PI) - Droop;
        var m = Camera.clone();
        if (Wide)
        {
            m.translate(Leaf, 0, Swell);
            m.rotateY(-turn * side);
            if (side < 0) m.translate(-Leaf, 0);
        }
        else
        {
            m.translate(0, Leaf, Swell);
            m.rotateX(turn * side);
            if (side < 0) m.translate(0, -Leaf);
        }
        return m;
    }
}
