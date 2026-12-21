using System.Numerics;

namespace DorotiGemApp;

// The cut as a solid: the planes gem.wgsl traces, their corners and faces, and
// how the mass lies. Lengths are logical pixels and z rises from the culet, or
// from the flat base of a cabochon.
internal sealed class Shape
{
    private static readonly Dictionary<(Cut, double), Shape> cache = [];

    public readonly (Vector3 Normal, float Reach)[] Planes;
    // Corners measured from the centre of mass, and each face's corners in order.
    public readonly Vector3[] Corners;
    public readonly (Vector3 Normal, int[] Corners)[] Faces;
    public readonly Vector3 Centre;
    // Moments about the cut's own axes for a unit mass. Every cut is symmetric about them.
    public readonly Vector3 Moment;
    public readonly float Radius;
    // A dome has no facets: its faces only stand in for the curve.
    public readonly bool Smooth;

    public static Shape Of(Cut cut, double wide)
    {
        lock (cache)
        {
            if (!cache.TryGetValue((cut, wide), out var shape)) cache[(cut, wide)] = shape = new(cut, wide);
            return shape;
        }
    }

    private readonly record struct P(double X, double Y, double Z)
    {
        public static P operator +(P a, P b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static P operator -(P a, P b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static P operator *(P a, double k) => new(a.X * k, a.Y * k, a.Z * k);
        public double Dot(P b) => X * b.X + Y * b.Y + Z * b.Z;
        public P Cross(P b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public Vector3 Single => new((float)X, (float)Y, (float)Z);
    }

    private Shape(Cut cut, double wide)
    {
        var planes = new List<(P N, double H)>();
        var corners = new List<P>();
        var faces = new List<(P N, int[] Corners)>();
        Smooth = cut == Cut.Cabochon;
        if (Smooth) Dome(wide, planes, corners, faces);
        else
        {
            Facets(cut, wide, planes);
            Meet(planes, corners, faces);
        }

        // Volume, centre and second moments from the tetrahedra the faces make with the origin.
        double volume = 0, xx = 0, yy = 0, zz = 0;
        var centre = new P();
        foreach (var (_, ring) in faces)
            for (int i = 1; i + 1 < ring.Length; i++)
            {
                P a = corners[ring[0]], b = corners[ring[i]], c = corners[ring[i + 1]];
                double part = a.Dot(b.Cross(c)) / 6;
                volume += part;
                centre += (a + b + c) * (part / 4);
                xx += part / 10 * (a.X * a.X + b.X * b.X + c.X * c.X + a.X * b.X + a.X * c.X + b.X * c.X);
                yy += part / 10 * (a.Y * a.Y + b.Y * b.Y + c.Y * c.Y + a.Y * b.Y + a.Y * c.Y + b.Y * c.Y);
                zz += part / 10 * (a.Z * a.Z + b.Z * b.Z + c.Z * c.Z + a.Z * b.Z + a.Z * c.Z + b.Z * c.Z);
            }
        centre *= 1 / volume;
        xx = xx / volume - centre.X * centre.X;
        yy = yy / volume - centre.Y * centre.Y;
        zz = zz / volume - centre.Z * centre.Z;

        Planes = [.. planes.Select(p => (p.N.Single, (float)p.H))];
        Centre = centre.Single;
        Moment = new((float)(yy + zz), (float)(xx + zz), (float)(xx + yy));
        Corners = [.. corners.Select(p => (p - centre).Single)];
        Faces = [.. faces.Select(f => (f.N.Single, f.Corners))];
        Radius = Corners.Max(p => p.Length());
    }

    // A cabochon: half an ellipsoid on a flat oval base, 128 long and 32 high.
    // gem.wgsl traces the curve itself. This is the same solid in flat pieces.
    private static void Dome(double wide, List<(P N, double H)> planes, List<P> corners, List<(P N, int[] Corners)> faces)
    {
        const int around = 24, rings = 6;
        const double high = 32;
        corners.Add(new(0, 0, high));
        for (int r = 1; r <= rings; r++)
            for (int k = 0; k < around; k++)
            {
                double polar = Math.PI / 2 * r / rings, turn = 2 * Math.PI * k / around;
                corners.Add(new(64 * Math.Sin(polar) * Math.Cos(turn), wide * Math.Sin(polar) * Math.Sin(turn),
                    r == rings ? 0 : high * Math.Cos(polar)));
            }
        int At(int r, int k) => 1 + (r - 1) * around + k % around;
        // Counter-clockwise seen from outside.
        void Face(params int[] ring)
        {
            P a = corners[ring[0]], b = corners[ring[1]], c = corners[ring[2]];
            var n = (b - a).Cross(c - a);
            n *= 1 / Math.Sqrt(n.Dot(n));
            planes.Add((n, n.Dot(a)));
            faces.Add((n, ring));
        }
        for (int k = 0; k < around; k++)
        {
            Face(0, At(1, k), At(1, k + 1));
            for (int r = 1; r < rings; r++) Face(At(r, k), At(r + 1, k), At(r + 1, k + 1), At(r, k + 1));
        }
        Face([.. Enumerable.Range(0, around).Select(k => At(rings, around - k))]);
    }

    private static void Facets(Cut cut, double wide, List<(P N, double H)> planes)
    {
        void Add(double x, double y, double z, double h) => planes.Add((new(x, y, z), h));
        (double X, double Y) Turned(double x, double y, double degrees)
        {
            double c = Math.Cos(degrees * Math.PI / 180), s = Math.Sin(degrees * Math.PI / 180);
            return (x * c - y * s, x * s + y * c);
        }
        // The same numbers as hull() in gem.wgsl.
        Add(0, 0, -1, 0);
        if (cut == Cut.Octahedron)
        {
            for (int k = 0; k < 4; k++)
            {
                var (x, y) = Turned(.57735, .57735, 90 * k);
                Add(x, y, .57735, 53.116);
                Add(x, y, -.57735, 0);
            }
        }
        else if (cut == Cut.Prism)
        {
            for (int k = 0; k < 6; k++)
            {
                var (x, y) = Turned(1, 0, 60 * k);
                Add(x, y, 0, 22.5);
                Add(x * .7859, y * .7859, .6184, 69.26 + 4.33 * (k % 2));
                Add(x * .7859, y * .7859, -.6184, 4.33 * (1 - k % 2));
            }
        }
        else if (cut == Cut.Brilliant)
        {
            Add(0, 0, 1, 74.52);
            for (int k = 0; k < 8; k++)
            {
                var (x, y) = Turned(1, 0, 45 * k);
                Add(x * .59296, y * .59296, .80523, 81.649);
                Add(x * .62542, y * .62542, -.78029, .842);
                var (sx, sy) = Turned(x, y, 22.5);
                Add(sx * .38152, sy * .38152, .92436, 81.749);
                foreach (double side in new[] { 11.25, -11.25 })
                {
                    var (gx, gy) = Turned(x, y, side);
                    Add(gx, gy, 0, 62.770);
                    Add(gx * .68016, gy * .68016, .73306, 82.476);
                    Add(gx * .64038, gy * .64038, -.76805, 1.626);
                }
            }
        }
        else
        {
            Add(0, 0, 1, 54.668);
            void Side(double x, double y, double w)
            {
                Add(x, y, 0, w);
                Add(x * .76604, y * .76604, .64279, w * .76604 + 26.655);
                Add(x * .58779, y * .58779, .80902, (w - 4.195) * .58779 + 37.594);
                Add(x * .37461, y * .37461, .92718, (w - 10.527) * .37461 + 47.349);
                Add(x * .78801, y * .78801, -.61566, w * .78801 - 23.068);
                Add(x * .64279, y * .64279, -.76604, (w - 7.032) * .64279 - 21.808);
                Add(x * .46175, y * .46175, -.88701, (w - 20.141) * .46175 - 15.494);
            }
            double cx = 1, cy = 0;
            for (int j = 0; j < 4; j++)
            {
                Side(cx, cy, wide * Math.Abs(cx) + 56 * Math.Abs(cy));
                double kx = (cx - cy) / wide, ky = (cx + cy) / 56, size = Math.Sqrt(kx * kx + ky * ky);
                Side(kx / size, ky / size, 1.69 / size);
                (cx, cy) = (-cy, cx);
            }
        }
    }

    private static void Meet(List<(P N, double H)> planes, List<P> corners, List<(P N, int[] Corners)> faces)
    {
        // Every corner is where three planes meet inside all the others.
        const double near = .02;
        for (int i = 0; i < planes.Count; i++)
            for (int j = i + 1; j < planes.Count; j++)
            {
                var edge = planes[i].N.Cross(planes[j].N);
                if (edge.Dot(edge) < 1e-9) continue;
                for (int k = j + 1; k < planes.Count; k++)
                {
                    double det = edge.Dot(planes[k].N);
                    if (Math.Abs(det) < 1e-7) continue;
                    var p = (planes[j].N.Cross(planes[k].N) * planes[i].H + planes[k].N.Cross(planes[i].N) * planes[j].H
                        + edge * planes[k].H) * (1 / det);
                    bool inside = true, known = false;
                    foreach (var (n, h) in planes)
                        if (n.Dot(p) > h + 1e-4) { inside = false; break; }
                    if (!inside) continue;
                    foreach (var q in corners)
                        if ((q - p).Dot(q - p) < near * near) { known = true; break; }
                    if (!known) corners.Add(p);
                }
            }

        foreach (var (n, h) in planes)
        {
            var on = Enumerable.Range(0, corners.Count).Where(i => Math.Abs(n.Dot(corners[i]) - h) < near).ToArray();
            if (on.Length < 3) continue;
            var middle = on.Aggregate(new P(), (sum, i) => sum + corners[i]) * (1.0 / on.Length);
            var u = corners[on[0]] - middle;
            var v = n.Cross(u);
            // Counter-clockwise seen from outside.
            Array.Sort(on.Select(i => Math.Atan2((corners[i] - middle).Dot(v), (corners[i] - middle).Dot(u))).ToArray(), on);
            faces.Add((n, on));
        }
    }

    // Where a ray enters and leaves the solid, in the cut's own coordinates.
    public bool Cross(Vector3 from, Vector3 along, out float enter, out float leave)
    {
        enter = float.MinValue;
        leave = float.MaxValue;
        foreach (var (n, h) in Planes)
        {
            float facing = Vector3.Dot(along, n), gap = h - Vector3.Dot(from, n);
            if (facing < -1e-6f) enter = MathF.Max(enter, gap / facing);
            else if (facing > 1e-6f) leave = MathF.Min(leave, gap / facing);
            else if (gap < 0) return false;
        }
        return enter < leave;
    }
}

// The stone as a rigid body on the paper. Positions are book coordinates: x and
// y on the page, z above it. The mass is one, so impulses are changes of speed.
internal sealed class Body
{
    public const float Gravity = 12000, Friction = .45f, Bounce = .22f;
    public const float Step = 1f / 480;
    // Corners this close to the paper already answer to it, which keeps a resting stone still.
    private const float Skin = 1.5f, Clatter = 90, Hush = .3f;

    public readonly Shape Shape;
    public Vector3 At, Speed, Spin;
    // Takes the cut's own axes to the book's.
    public Quaternion Turn = Quaternion.Identity;
    public bool Asleep { get; private set; }
    public bool Touching { get; private set; }
    public bool Held => grip != null;

    private Vector3? grip;
    private Vector2 holdAt, holdLean;
    private float quiet, poised;
    private int beat;
    private Vector3 right, ahead, up;
    private readonly Vector3[] arm;
    private readonly float[] gap, press, rebound;
    private readonly Vector2[] rub;
    private readonly int[] live, seen;

    public Body(Shape shape)
    {
        Shape = shape;
        int n = shape.Corners.Length;
        arm = new Vector3[n];
        gap = new float[n];
        press = new float[n];
        rebound = new float[n];
        rub = new Vector2[n];
        live = new int[n];
        seen = new int[n];
    }

    public Vector3 Out(Vector3 own) => Vector3.Transform(own, Turn);
    public Vector3 In(Vector3 book) => Vector3.Transform(book, Quaternion.Conjugate(Turn));
    public float Top => Shape.Corners.Max(p => Out(p).Z) + At.Z;
    private float Low => Shape.Corners.Min(p => Out(p).Z) + At.Z;

    public void Wake()
    {
        Asleep = false;
        quiet = 0;
    }

    // Balanced on the culet or the base, turned about its axis and tipped a little towards one side.
    public void Stand(float turn, float lean, float towards)
    {
        var tip = Quaternion.CreateFromAxisAngle(new(-MathF.Sin(towards), MathF.Cos(towards), 0), lean);
        Turn = Quaternion.Normalize(tip * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn));
        Speed = Spin = Vector3.Zero;
        Ground();
        Wake();
    }

    public void Ground() => At.Z -= Low;

    public void Swing(float angle)
    {
        var about = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
        Turn = Quaternion.Normalize(about * Turn);
        Speed = Vector3.Transform(Speed, about);
        Spin = Vector3.Transform(Spin, about);
    }

    // The point of the stone under the finger stays on the finger's line of
    // sight: at height z that line crosses the book at `at + lean * z`.
    public void Grab(Vector3 point, Vector2 at, Vector2 lean)
    {
        grip = In(point - At);
        Follow(at, lean);
    }

    public void Follow(Vector2 at, Vector2 lean)
    {
        holdAt = at;
        holdLean = lean;
        Wake();
    }

    public void Drop() => grip = null;

    public void Halt()
    {
        Speed = Spin = Vector3.Zero;
    }

    // Runs to rest without being watched.
    public void Settle(Vector3 weight)
    {
        Wake();
        for (int i = 0; i < 4 * 480 && !Asleep; i++) Advance(weight);
        Halt();
        Asleep = true;
    }

    private Vector3 Yield(Vector3 torque) =>
        right * (Vector3.Dot(right, torque) / Shape.Moment.X) + ahead * (Vector3.Dot(ahead, torque) / Shape.Moment.Y)
        + up * (Vector3.Dot(up, torque) / Shape.Moment.Z);

    private void Push(Vector3 at, Vector3 impulse)
    {
        Speed += impulse;
        Spin += Yield(Vector3.Cross(at, impulse));
    }

    private Vector3 SpeedAt(Vector3 at) => Speed + Vector3.Cross(Spin, at);

    // How much speed a unit impulse along a direction gives the point it acts on.
    private float Give(Vector3 at, Vector3 along) =>
        1 + Vector3.Dot(along, Vector3.Cross(Yield(Vector3.Cross(at, along)), at));

    // The stone rests only where its weight falls well inside the corners that
    // bear it. The narrowest side of that footing is square to one of its edges,
    // and that is the way the stone would go over.
    private bool Footed(int count, out Vector2 weak)
    {
        int bearing = 0;
        for (int k = 0; k < count; k++)
            if (gap[live[k]] < .25f) live[bearing++] = live[k];
        weak = new(1, 0);
        float margin = bearing > 1 ? float.MaxValue : 0;
        for (int a = 0; a < bearing; a++)
            for (int b = 0; b < bearing; b++)
            {
                var edge = new Vector2(arm[live[b]].Y - arm[live[a]].Y, arm[live[a]].X - arm[live[b]].X);
                if (a == b || edge.LengthSquared() < 1e-4f) continue;
                edge = Vector2.Normalize(edge);
                float reach = float.MinValue;
                for (int k = 0; k < bearing; k++)
                    reach = MathF.Max(reach, arm[live[k]].X * edge.X + arm[live[k]].Y * edge.Y);
                if (reach < margin) (margin, weak) = (reach, edge);
            }
        return margin > 3;
    }

    // A dome has no footing to measure. It rests where leaning any way at all
    // would lift its weight, and otherwise goes the way that lowers it most.
    private bool Cradled(out Vector2 weak)
    {
        weak = new(1, 0);
        float least = Height(new(right.Z, ahead.Z, up.Z)) - .25f;
        bool held = true;
        for (int k = 0; k < 12; k++)
        {
            var (s, c) = MathF.SinCos(k * MathF.Tau / 12);
            // Leant .3 rad that way.
            var lean = new Vector3(-.2955f * c, -.2955f * s, .9553f);
            float then = Height(new(Vector3.Dot(right, lean), Vector3.Dot(ahead, lean), Vector3.Dot(up, lean)));
            if (then >= least) continue;
            least = then;
            weak = new(c, s);
            held = false;
        }
        return held;
    }

    // How high the centre of mass stands with this direction of the stone's own turned up.
    private float Height(Vector3 rise)
    {
        float low = float.MaxValue;
        foreach (var p in Shape.Corners) low = MathF.Min(low, Vector3.Dot(p, rise));
        return -low;
    }

    // One step of 1/480 s under the given acceleration, gravity included.
    public void Advance(Vector3 weight)
    {
        if (Asleep) return;
        const float h = Step;
        right = Out(Vector3.UnitX);
        ahead = Out(Vector3.UnitY);
        up = Out(Vector3.UnitZ);
        Speed += weight * h;

        // Corners at or near the paper. One that has sunk in lifts the whole stone back out.
        int count = 0;
        float low = 0;
        var rise = new Vector3(right.Z, ahead.Z, up.Z);
        for (int i = 0; i < arm.Length; i++)
        {
            var own = Shape.Corners[i];
            float z = At.Z + Vector3.Dot(rise, own);
            if (z >= Skin) continue;
            low = MathF.Min(low, z);
            arm[i] = right * own.X + ahead * own.Y + up * own.Z;
            gap[i] = z;
            live[count++] = i;
        }
        At.Z -= low;
        Touching = false;
        beat++;
        for (int k = 0; k < count; k++)
        {
            int i = live[k];
            gap[i] -= low;
            float closing = SpeedAt(arm[i]).Z;
            rebound[i] = gap[i] < .25f && closing < -Clatter ? -Bounce * closing : 0;
            Touching |= gap[i] < .25f;
            // A corner that was already bearing starts from the load it carried.
            if (seen[i] != beat - 1)
            {
                press[i] = 0;
                rub[i] = Vector2.Zero;
            }
            seen[i] = beat;
        }
        for (int k = 0; k < count; k++)
        {
            int i = live[k];
            Push(arm[i], new(rub[i].X, rub[i].Y, press[i]));
        }

        Vector3 hold = default;
        Vector2 need = default, drawn = default;
        float k00 = 0, k01 = 0, k11 = 0;
        if (grip is { } held)
        {
            hold = Out(held);
            var miss = new Vector2(At.X + hold.X, At.Y + hold.Y) - holdAt - holdLean * (At.Z + hold.Z);
            need = -miss * (.25f / h);
            if (need.Length() > 9000) need *= 9000 / need.Length();
            k00 = Give(hold, Vector3.UnitX);
            k11 = Give(hold, Vector3.UnitY);
            k01 = Vector3.Dot(Vector3.UnitX, Vector3.Cross(Yield(Vector3.Cross(hold, Vector3.UnitY)), hold));
        }

        for (int pass = 0; pass < 8; pass++)
        {
            if (grip != null)
            {
                var v = SpeedAt(hold);
                float ex = need.X - v.X, ey = need.Y - v.Y, det = k00 * k11 - k01 * k01;
                var next = drawn + new Vector2((k11 * ex - k01 * ey) / det, (k00 * ey - k01 * ex) / det);
                // A hand only pulls so hard.
                const float most = 70 * Gravity * h;
                if (next.Length() > most) next *= most / next.Length();
                Push(hold, new(next.X - drawn.X, next.Y - drawn.Y, 0));
                drawn = next;
            }
            for (int k = 0; k < count; k++)
            {
                int i = live[k];
                var r = arm[i];
                float want = rebound[i] > 0 ? rebound[i] : -gap[i] / h;
                float next = MathF.Max(0, press[i] + (want - SpeedAt(r).Z) / Give(r, Vector3.UnitZ));
                Push(r, new(0, 0, next - press[i]));
                press[i] = next;
                var slip = SpeedAt(r);
                var grab = rub[i] - new Vector2(slip.X / Give(r, Vector3.UnitX), slip.Y / Give(r, Vector3.UnitY));
                float limit = Friction * press[i];
                if (grab.Length() > limit) grab *= limit / MathF.Max(grab.Length(), 1e-9f);
                Push(r, new(grab.X - rub[i].X, grab.Y - rub[i].Y, 0));
                rub[i] = grab;
            }
        }

        var weak = new Vector2(1, 0);
        bool steady = Touching && (Shape.Smooth
            ? Speed.LengthSquared() < 400 && Spin.LengthSquared() < .3f && Cradled(out weak)
            : Footed(count, out weak));

        // Paper gives a little under a rolling facet, and a fingertip resists a twist.
        float whirl = Spin.Length();
        if (whirl > 0)
        {
            float drag = (Touching ? 3 * whirl : .1f * whirl) + (steady ? 5 : 0) + (grip != null ? 7 * whirl : 0);
            Spin *= MathF.Max(0, 1 - drag * h / whirl);
        }
        At += Speed * h;
        var turn = new Quaternion(Spin * (h / 2), 0) * Turn;
        Turn = Quaternion.Normalize(new(Turn.X + turn.X, Turn.Y + turn.Y, Turn.Z + turn.Z, Turn.W + turn.W));

        bool still = Speed.LengthSquared() < 36 && Spin.LengthSquared() < .02f;
        quiet = still && (steady || grip != null) ? quiet + h : 0;
        // A culet is no footing: poised on one, or on an edge, the stone goes over the nearer way.
        bool slow = Speed.LengthSquared() < 400 && Spin.LengthSquared() < .3f;
        poised = slow && Touching && !steady && grip == null ? poised + h : 0;
        if (poised > .15f)
        {
            Spin += new Vector3(-weak.Y, weak.X, 0) * 3;
            poised = 0;
        }
        if (quiet >= Hush)
        {
            Halt();
            Asleep = true;
        }
    }
}
