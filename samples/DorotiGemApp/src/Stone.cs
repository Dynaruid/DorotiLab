using Doroti.Framework.Gestures;
using Doroti.Framework.Scheduler;
using Doroti.Runtime;
using Doroti.Ui;
using System.Numerics;
using Vector3 = System.Numerics.Vector3;
using static System.Math;

namespace DorotiGemApp;

internal enum Mineral { Crystal, Ruby, Sapphire }
internal enum Cut { Step, Brilliant }
internal enum Quality { Low, Medium, High }

// Columns of the stone-to-screen transform, shared by hit testing, the
// fallback painter and the fragment shader.
internal readonly record struct Basis(Offset X, Offset Y)
{
    public Offset Map(Offset p) => X * p.dx + Y * p.dy;
    public Offset Local(Offset v) => new Offset(Y.dy * v.dx - Y.dx * v.dy,
        X.dx * v.dy - X.dy * v.dx) / (X.dx * Y.dy - X.dy * Y.dx);
}

internal sealed class Stone
{
    public const double StepAngle = PI / 12;
    // The lamp's elevation.
    public const double Elevation = PI / 4;
    // How far into the stone a fingertip takes hold, from its skin towards its weight.
    private const float Grip = .5f;
    private const double Heading = -.55, Fling = 1400;
    public BookView View { get; private set; } = null!;
    // The stone itself: it lies on the paper, slides, rocks and rolls over as a solid would.
    public Body Body { get; private set; }
    // The paper under the stone's centre of mass, on the book and on screen.
    public Offset Place => new(Body.At.X, Body.At.Y);
    public Offset Center => View.Project(Place);
    public bool Reduced { get; private set; }
    public Mineral Mineral;
    public Cut Cut
    {
        get => cut;
        set
        {
            if (cut == value) return;
            cut = value;
            double heading = Atan2(Body.Out(Vector3.UnitX).Y, Body.Out(Vector3.UnitX).X);
            var at = Body.At;
            Body = new(Form) { At = at };
            Raise(heading);
        }
    }
    public Quality Quality = Quality.High;
    public double Refraction = .56, Dispersion = .5, Light = .135;
    public Offset Beam => new(Cos(Light * Tau), Sin(Light * Tau));
    public Offset Half => cut == Cut.Step ? new(76, 56) : new(64, 64);
    private Shape Form => Shape.Of(cut, Half.dx / Half.dy * 56);
    public int Spread { get; private set; }
    public int Turn { get; private set; }
    public double Progress { get; private set; }
    public bool Moved, Turned;
    public long? Pointer { get; private set; }
    public bool Turning => Turn != 0 || Riffling;
    // Keep Spread as a bookmark. Each leaf follows the same timeline in reverse on return.
    public const int ControlsSpread = 5;
    private const double LeafTime = .36, Interval = .125;
    private double riffle;
    private Offset bookmark, plate;
    // Centre the visible stone, accounting for its height above the specimen plate.
    private Offset Preview => View.Specimen - View.Rise(View.Specimen) * Body.At.Z;
    private double DurationToControls => (ControlsSpread - Spread - 1) * Interval + LeafTime;
    public bool Controls { get; private set; }
    public bool Riffling => riffle != (Controls ? DurationToControls : 0);
    public double LeafProgress(int spread)
    {
        double t = Clamp((riffle - (spread - Spread) * Interval) / LeafTime, 0, 1);
        return t + .55 * t * (1 - t) * (2 * t - 1);
    }
    public bool OnBook => View.Inside(Place);
    public string Location => !OnBook ? "desk" : View.Axis(Place) < View.Leaf
        ? View.Wide ? "left page" : "upper page" : View.Wide ? "right page" : "lower page";

    private readonly Ticker ticker;
    private readonly Action redraw;
    private VelocityTracker? tracker;
    private Cut cut;
    private Offset start, slip;
    private bool completing, commit, landed;
    private double previous, owed, reach;
    private static readonly Vector3 Weight = new(0, 0, -Body.Gravity);

    public Stone(Action redraw)
    {
        this.redraw = redraw;
        ticker = new Ticker(Tick);
        Body = new(Form);
    }

    public void Configure(double width, double height, bool reduced)
    {
        if (View != null && View.Width == width && View.Height == height && reduced == Reduced) return;
        var next = new BookView(width, height);
        Reduced = reduced;
        if (View == null)
        {
            View = next;
            Put(next.Start);
            Raise(Heading);
            return;
        }
        Cancel();
        var at = next.Relocate(View, Center);
        if (Controls) bookmark = next.Relocate(View, bookmark);
        View = next;
        Put(Controls ? plate = Preview : Bound(at));
    }

    private void Put(Offset center)
    {
        var p = View.Paper(center);
        Body.At.X = (float)p.dx;
        Body.At.Y = (float)p.dy;
    }

    // Screen offsets of one step along the book's x and y, at a point of the paper.
    public Basis Axes(Offset center)
    {
        var p = View.Paper(center);
        return new(View.Project(p + new Offset(1, 0)) - center, View.Project(p + new Offset(0, 1)) - center);
    }

    // Follows the reader's line of sight through a screen point into the stone,
    // as the shader does, and finds where a fingertip there takes hold.
    private bool Aim(Offset point, out Vector3 hold)
    {
        var center = Center;
        var axes = Axes(center);
        Offset q = axes.Local(point - center), lean = axes.Local(View.Rise(center));
        var along = Vector3.Normalize(new((float)lean.dx, (float)lean.dy, -1));
        var from = new Vector3((float)q.dx, (float)q.dy, -Body.At.Z) - along * 400;
        hold = default;
        if (!Body.Shape.Cross(Body.In(from) + Body.Shape.Centre, Body.In(along), out float enter, out float leave)) return false;
        float deep = Clamp(-Vector3.Dot(from, along), enter, leave);
        hold = Body.At + from + along * (enter + (deep - enter) * Grip);
        return true;
    }

    public bool Hit(Offset point) => Aim(point, out _);
    private Offset Bound(Offset p) => new(Clamp(p.dx, 0, View.Width), Clamp(p.dy, 0, View.Height));
    private bool CanTurn(int side) => Spread + side is >= 0 and <= 2;
    private static Vector2 Single(Offset p) => new((float)p.dx, (float)p.dy);

    // Stood on its culet and left to itself, a stone goes over onto a pavilion facet.
    // It leans towards the reader, who then looks into the table.
    private void Raise(double heading)
    {
        double towards = heading + (Cos(heading) < 0 ? -PI / 2 : PI / 2);
        Body.At.Z = 0;
        Body.Stand((float)heading, .14f, (float)towards);
        if (Reduced) Rest();
        else Animate();
    }

    // Comes to rest at once, where the motion itself is not to be shown.
    private void Rest()
    {
        if (!Body.Asleep) Body.Settle(Weight);
        Keep();
    }

    // The centre stays on screen. A stone that reaches the edge stops there.
    private void Keep()
    {
        var center = Center;
        var inside = Bound(center);
        if (inside != center)
        {
            Put(inside);
            Body.Speed.X = Body.Speed.Y = 0;
        }
        if (Controls && !Riffling) plate = inside;
    }

    public void Reset()
    {
        Cancel();
        if (Controls)
        {
            bookmark = View.Start;
            Put(Preview);
        }
        else Put(View.Start);
        Raise(Heading);
    }

    public void Nudge(Offset distance, double radians)
    {
        if (Pointer != null || Turning || Controls) return;
        Put(Bound(Center + distance));
        Body.Swing((float)radians);
        Moved = true;
    }

    public void ShowControls(bool show)
    {
        if (show == Controls) return;
        if (!Riffling)
        {
            Cancel();
            if (show)
            {
                bookmark = Center;
                plate = Preview;
            }
        }
        Controls = show;
        if (Reduced || !Riffling) SetRiffle(show ? DurationToControls : 0);
        else Animate();
    }

    private void SetRiffle(double time)
    {
        riffle = Clamp(time, 0, DurationToControls);
        double t = Min(1, riffle / .21);
        Put(bookmark.LerpTo(plate, t * t * (3 - 2 * t)));
    }

    public bool Begin(long id, PointerDeviceKind kind, Offset point, Duration time, bool stone)
    {
        if (Pointer != null || Turning || Controls) return false;
        if (stone)
        {
            if (!Aim(point, out var hold)) return false;
            // Whatever the two projections disagree by at the outset stays as it is.
            var (at, lean) = View.Sight(point);
            slip = new Offset(hold.X, hold.Y) - at - lean * hold.Z;
            Body.Grab(hold, Single(at + slip), Single(lean));
            Animate();
        }
        else
        {
            var p = View.Paper(point);
            double a = View.Axis(p);
            int side = a < View.Leaf ? -1 : 1;
            if (!View.Inside(p) || Min(a, 2 * View.Leaf - a) > 48 || !CanTurn(side)) return false;
            Turn = side;
        }
        Pointer = id;
        start = point;
        tracker = new(kind);
        tracker.addPosition(time, point);
        return true;
    }

    public void Move(long id, Offset point, Duration time)
    {
        if (Pointer != id) return;
        tracker!.addPosition(time, point);
        if (Turning)
        {
            double delta = View.Axis(View.Paper(start) - View.Paper(point)) * Turn;
            if (!Reduced) SetProgress(Clamp(delta / (2 * View.Leaf), 0, 1));
            return;
        }
        // The point taken hold of stays under the fingertip. The rest of the
        // stone follows as the paper's friction lets it.
        var (at, lean) = View.Sight(point);
        Body.Follow(Single(at + slip), Single(lean));
        Animate();
        if ((point - start).distance > 1) Moved = true;
    }

    public void Release(long id, Offset point, Duration time)
    {
        if (Pointer != id) return;
        var speed = tracker!.getVelocityEstimateAt(time)?.pixelsPerSecond ?? Offset.zero;
        Pointer = null;
        if (Turning)
        {
            var p = View.Paper(start);
            double travel = View.Axis(p - View.Paper(point)) * Turn;
            bool corner = Min(View.Cross(p), View.Across - View.Cross(p)) <= 48 && (point - start).distance < 8;
            Finish(corner || travel > View.Leaf || -View.Axis(speed) * Turn > 520);
            return;
        }
        Body.Drop();
        if (Reduced)
        {
            Body.Halt();
            Rest();
            return;
        }
        // Let go, it keeps the speed it had, short of being thrown across the room.
        double pace = Sqrt(Body.Speed.X * Body.Speed.X + Body.Speed.Y * Body.Speed.Y);
        if (pace > Fling)
        {
            Body.Speed *= (float)(Fling / pace);
            Body.Spin *= (float)(Fling / pace);
        }
        Body.Wake();
        Animate();
    }

    public void Page(int side)
    {
        if (Turning || Controls || Pointer != null || !CanTurn(side)) return;
        Turn = side;
        Finish(true);
    }

    private void Finish(bool forward)
    {
        commit = forward;
        completing = true;
        if (Reduced) EndTurn();
        else Animate();
    }

    private void EndTurn()
    {
        if (commit) { Spread += Turn; Turned = true; }
        Progress = 0;
        Turn = 0;
        reach = 0;
        completing = commit = landed = false;
    }

    // How far the stone lies out on the leaf being lifted. Negative on the facing page.
    private double Along => (View.Axis(Place) - View.Leaf) * Turn;

    private void SetProgress(double value)
    {
        double old = Progress;
        Progress = value;
        if (Reduced || !View.Inside(Place)) return;
        double along = Along;
        if (along > 0 && value > old)
        {
            // The leaf is a slope under it now. Run() works out what that does.
            Body.Wake();
            Animate();
        }
        if (!landed && along <= 0 && value > old && Cos(PI * value) * View.Leaf <= along)
        {
            // The leaf coming over slips in under the stone and jolts it.
            landed = true;
            var push = View.Point(-Turn, 0);
            Body.Wake();
            Body.Speed += new Vector3((float)push.dx * 90, (float)push.dy * 90, 330);
            Body.Spin += new Vector3(-(float)push.dy, (float)push.dx, 0) * 1.2f;
            Animate();
        }
    }

    private void Animate()
    {
        if (ticker.isActive) return;
        previous = owed = 0;
        ticker.start();
    }

    // One step of the stone's motion.
    private void Run()
    {
        var weight = Weight;
        double along = Turn != 0 && !Reduced && View.Inside(Place) ? Along : 0;
        var inward = View.Point(-Turn, 0);
        if (along > 0)
        {
            // On a lifted leaf the stone's weight pulls it down the slope towards
            // the spine. Past upright the leaf can only shed it.
            double tilt = Min(PI * Progress, PI / 2), hold = Min(1, along / View.Gutter);
            var down = inward * (Sin(tilt) * hold * Body.Gravity);
            weight = new((float)down.dx, (float)down.dy, -(float)(Body.Gravity * (1 - hold * (1 - Max(Cos(tilt), .15)))));
            reach = Max(reach, along);
        }
        Body.Advance(weight);
        if (along <= 0) return;
        // It comes off the leaf no faster than the facing page can stop it
        // about as far from the spine as it set out.
        double margin = Min(View.Leaf / 2, 96);
        double most = Sqrt(2 * Body.Friction * Body.Gravity * Clamp(reach, margin, View.Leaf - margin));
        double pace = Body.Speed.X * inward.dx + Body.Speed.Y * inward.dy;
        if (pace > most)
        {
            Body.Speed.X -= (float)((pace - most) * inward.dx);
            Body.Speed.Y -= (float)((pace - most) * inward.dy);
        }
    }

    private void Tick(Duration elapsed)
    {
        double now = elapsed.inMicroseconds / 1e6;
        double dt = Min(now - previous, .05);
        previous = now;
        if (Riffling) SetRiffle(riffle + (Controls ? dt : -dt));
        if (completing)
        {
            SetProgress(Clamp(Progress + (commit ? dt : -dt) / .52, 0, 1));
            if (Progress == (commit ? 1 : 0)) EndTurn();
        }
        if (!Riffling && !Body.Asleep)
        {
            for (owed += dt; owed >= Body.Step && !Body.Asleep; owed -= Body.Step) Run();
            Keep();
        }
        if (!Riffling && !completing && Body.Asleep) ticker.stop();
        redraw();
    }

    public void Cancel()
    {
        if (Riffling) SetRiffle(Controls ? DurationToControls : 0);
        Pointer = null;
        commit = false;
        EndTurn();
        Body.Drop();
        if (!Body.Asleep)
        {
            Body.Halt();
            Rest();
        }
        if (ticker.isActive) ticker.stop();
    }

    public void Dispose() => ticker.dispose();
}
