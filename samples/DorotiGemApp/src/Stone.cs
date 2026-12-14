using Doroti.Framework.Gestures;
using Doroti.Framework.Physics;
using Doroti.Framework.Scheduler;
using Doroti.Runtime;
using Doroti.Ui;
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
    // Height of the widest part of the stone above the paper, and the lamp's elevation.
    public const double Girdle = 39, Elevation = PI / 4;
    public BookView View { get; private set; } = null!;
    public Offset Center { get; private set; }
    public double Angle { get; private set; } = -.18;
    public bool Reduced { get; private set; }
    public Mineral Mineral;
    public Cut Cut;
    public Quality Quality = Quality.High;
    public double Refraction = .56, Dispersion = .5, Light = .135;
    public Offset Beam => new(Cos(Light * Tau), Sin(Light * Tau));
    // The outline the eye sees floats above the contact point by the girdle's height.
    public Offset Top(Offset center) => center + View.Rise(center) * Girdle;
    public Offset Half => Cut == Cut.Step ? new(76, 56) : new(64, 64);
    public int Spread { get; private set; }
    public int Turn { get; private set; }
    public double Progress { get; private set; }
    public double Lift { get; private set; }
    public bool Moved, Turned;
    public long? Pointer { get; private set; }
    public bool Turning => Turn != 0 || Riffling;
    // Keep Spread as a bookmark. Each leaf follows the same timeline in reverse on return.
    public const int ControlsSpread = 5;
    private const double LeafTime = .36, Interval = .125;
    private double riffle;
    private Offset bookmark;
    // Centre the visible outline, accounting for its height above the specimen plate.
    private Offset Preview => View.Specimen - View.Rise(View.Specimen) * Girdle;
    private double DurationToControls => (ControlsSpread - Spread - 1) * Interval + LeafTime;
    public bool Controls { get; private set; }
    public bool Riffling => riffle != (Controls ? DurationToControls : 0);
    public double LeafProgress(int spread)
    {
        double t = Clamp((riffle - (spread - Spread) * Interval) / LeafTime, 0, 1);
        return t + .55 * t * (1 - t) * (2 * t - 1);
    }
    public bool OnBook => View.Inside(View.Paper(Center));
    public string Location => !OnBook ? "desk" : View.Axis(View.Paper(Center)) < View.Leaf
        ? View.Wide ? "left page" : "upper page" : View.Wide ? "right page" : "lower page";

    private readonly Ticker ticker;
    private readonly Action redraw;
    private VelocityTracker? tracker;
    private Offset start, grab;
    private bool spin, completing, commit, sliding, landed;
    private double previous, slideTime, liftTime, coastTime, spinSpeed, lastAngle;
    private Duration lastEvent;
    private Offset slideFrom, slideTo, coastFrom, velocity;
    private readonly FrictionSimulation coast = new(Exp(-15), 0, 1);

    public Stone(Action redraw)
    {
        this.redraw = redraw;
        ticker = new Ticker(Tick);
    }

    public void Configure(double width, double height, bool reduced)
    {
        if (View != null && View.Width == width && View.Height == height && reduced == Reduced) return;
        Cancel();
        var next = new BookView(width, height);
        if (View == null) Center = next.Start;
        else if (Controls) bookmark = next.Relocate(View, bookmark);
        else Center = next.Relocate(View, Center);
        View = next;
        Reduced = reduced;
        Center = Controls ? Preview : Bound(Center);
    }

    public Basis Axes(Offset center, double angle)
    {
        var p = View.Paper(center);
        var x = View.Project(p + new Offset(1, 0)) - center;
        var y = View.Project(p + new Offset(0, 1)) - center;
        return new(x * Cos(angle) + y * Sin(angle), y * Cos(angle) - x * Sin(angle));
    }

    public double Radius(Offset local)
    {
        double x = Abs(local.dx / Half.dx), y = Abs(local.dy / Half.dy);
        return Cut == Cut.Step ? Max(Max(x, y), (x + y) / 1.69) : Sqrt(x*x + y*y);
    }

    public bool Hit(Offset point) => Radius(Axes(Center, Angle).Local(point - Top(Center))) <= 1;
    private Offset Bound(Offset p) => new(Clamp(p.dx, 0, View.Width), Clamp(p.dy, 0, View.Height));
    private bool CanTurn(int side) => Spread + side is >= 0 and <= 2;

    public void Reset()
    {
        Cancel();
        if (Controls) bookmark = View.Start;
        else Center = View.Start;
        Angle = -.18;
    }

    public void Nudge(Offset distance, double radians)
    {
        if (Pointer != null || Turning || Controls) return;
        StopMotion();
        Center = Bound(Center + distance);
        Angle += radians;
        Moved = true;
    }

    public void ShowControls(bool show)
    {
        if (show == Controls) return;
        if (!Riffling)
        {
            Cancel();
            if (show) bookmark = Center;
        }
        Controls = show;
        if (Reduced || !Riffling) SetRiffle(show ? DurationToControls : 0);
        else Animate();
    }

    private void SetRiffle(double time)
    {
        riffle = Clamp(time, 0, DurationToControls);
        double t = Min(1, riffle / .21);
        Center = bookmark.LerpTo(Preview, t * t * (3 - 2 * t));
    }

    public bool Begin(long id, PointerDeviceKind kind, Offset point, Duration time, bool stone)
    {
        if (Pointer != null || Turning || Controls) return false;
        var p = View.Paper(point);
        if (!stone)
        {
            double a = View.Axis(p);
            int side = a < View.Leaf ? -1 : 1;
            if (!View.Inside(p) || Min(a, 2 * View.Leaf - a) > 48 || !CanTurn(side)) return false;
            Turn = side;
        }
        StopMotion();
        Pointer = id;
        start = point;
        grab = Axes(Center, Angle).Local(point - Top(Center));
        spin = Radius(grab) > .25;
        tracker = new(kind);
        tracker.addPosition(time, point);
        lastEvent = time;
        lastAngle = Angle;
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
        }
        else
        {
            // The centre trails the contact along the radius. Solve in the
            // paper's basis, then refine the scale at the new centre.
            if (spin)
            {
                var pull = Axes(Center, 0).Local(point - Top(Center));
                if (pull.distance > .01)
                    Angle += IEEERemainder(pull.direction - grab.direction - Angle, Tau);
            }
            var next = Center;
            for (int i = 0; i < 3; i++) next = point - Axes(next, Angle).Map(grab) - View.Rise(next) * Girdle;
            Center = Bound(next);
            double dt = (time - lastEvent).inMicroseconds / 1e6;
            if (dt > 0) spinSpeed = Clamp((Angle - lastAngle) / dt, -8, 8);
            lastAngle = Angle;
            if ((point - start).distance > 1) Moved = true;
        }
        lastEvent = time;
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
        }
        else if (!Reduced && speed.distance > 25)
        {
            velocity = speed * Min(1, 1200 / speed.distance);
            coastFrom = Center;
            coastTime = 0;
            Animate();
        }
    }

    public void Page(int side)
    {
        if (Turning || Controls || Pointer != null || !CanTurn(side)) return;
        StopMotion();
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
        completing = commit = landed = false;
    }

    private void Slide(Offset end)
    {
        slideFrom = Center;
        slideTo = end;
        slideTime = 0;
        sliding = !Reduced && slideFrom != slideTo;
        if (!sliding) Center = end;
    }

    private void SetProgress(double value)
    {
        double old = Progress;
        Progress = value;
        var p = View.Paper(Center);
        if (!View.Inside(p)) return;
        double along = (View.Axis(p) - View.Leaf) * Turn;
        if (value > 12.0 / 180 && along > 0 && !sliding)
        {
            double margin = Min(View.Leaf / 2, 96);
            double distance = Clamp(along, margin, View.Leaf - margin);
            double pad = Min(View.Across / 2, 96);
            Slide(View.Project(View.Point(View.Leaf - Turn * distance, Clamp(View.Cross(p), pad, View.Across - pad))));
            Animate();
        }
        if (sliding && value >= .47) { Center = slideTo; sliding = false; }
        double target = (View.Axis(View.Paper(Center)) - View.Leaf) * Turn;
        if (!landed && target <= 0 && value > old && Cos(PI * value) * View.Leaf <= target)
        {
            landed = true;
            liftTime = .16;
            var push = View.Point(-Turn * 3.6, 0);
            Slide(Center + push);
            Animate();
        }
    }

    private void Animate()
    {
        if (ticker.isActive) return;
        previous = 0;
        ticker.start();
    }

    private void Tick(Duration elapsed)
    {
        double now = elapsed.inMicroseconds / 1e6;
        double dt = now - previous;
        previous = now;
        if (Riffling) SetRiffle(riffle + (Controls ? dt : -dt));
        if (completing)
        {
            SetProgress(Clamp(Progress + (commit ? dt : -dt) / .52, 0, 1));
            if (Progress == (commit ? 1 : 0)) EndTurn();
        }
        if (sliding)
        {
            slideTime = Min(1, slideTime + dt / .16);
            Center = slideFrom.LerpTo(slideTo, slideTime * slideTime * (3 - 2 * slideTime));
            sliding = slideTime < 1;
        }
        liftTime = Max(0, liftTime - dt);
        Lift = Sin(PI * liftTime / .16);
        if (velocity != Offset.zero)
        {
            double old = coast.x(coastTime);
            coastTime = Min(.24, coastTime + dt);
            double travel = coast.x(coastTime);
            var next = coastFrom + velocity * travel;
            Center = Bound(next);
            Angle += spinSpeed * (travel - old);
            if (next != Center || coastTime >= .24) velocity = Offset.zero;
        }
        if (!Riffling && !sliding && !completing && liftTime <= 0 && velocity == Offset.zero) ticker.stop();
        redraw();
    }

    private void StopMotion()
    {
        velocity = Offset.zero;
        sliding = false;
        Lift = liftTime = spinSpeed = 0;
        if (ticker.isActive) ticker.stop();
    }

    public void Cancel()
    {
        if (Riffling) SetRiffle(Controls ? DurationToControls : 0);
        Pointer = null;
        commit = false;
        EndTurn();
        StopMotion();
    }

    public void Dispose() => ticker.dispose();
}
