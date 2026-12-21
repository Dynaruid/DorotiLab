using System.Runtime.CompilerServices;
using Doroti.Runtime;

namespace Doroti.Ui;

public class Color : IEquatable<Color>
{
    protected Color()
        : this(0U) { }

    public Color(uint value) => this.value = value;

    public Color(long value)
        : this(unchecked((uint)value)) { }

    public Color(double alpha, double red, double green, double blue, ColorSpace? colorSpace = null)
        : this(
            (uint)(
                (ClampChannel(alpha) << 24)
                | (ClampChannel(red) << 16)
                | (ClampChannel(green) << 8)
                | ClampChannel(blue)
            )
        ) => this.colorSpace = colorSpace ?? ColorSpace.sRGB;

    public virtual uint value { get; }
    public virtual ColorSpace colorSpace { get; } = ColorSpace.sRGB;

    public static Color fromARGB(long alpha, long red, long green, long blue) =>
        new(
            ((uint)Math.Clamp(alpha, 0, 255) << 24)
                | ((uint)Math.Clamp(red, 0, 255) << 16)
                | ((uint)Math.Clamp(green, 0, 255) << 8)
                | (uint)Math.Clamp(blue, 0, 255)
        );

    public static Color CreateFromARGB(long alpha, long red, long green, long blue) =>
        fromARGB(alpha, red, green, blue);

    public static Color fromRGBO(long red, long green, long blue, double opacity) =>
        fromARGB((long)Math.Round(Math.Clamp(opacity, 0, 1) * 255), red, green, blue);

    public static Color from(
        double alpha,
        double red,
        double green,
        double blue,
        ColorSpace colorSpace = ColorSpace.sRGB
    ) => new(alpha, red, green, blue, colorSpace);

    public static Color? lerp(Color? a, Color? b, double t)
    {
        if (a is null && b is null)
        {
            return null;
        }

        var begin = a ?? new Color(0U);
        var end = b ?? new Color(0U);
        return fromARGB(
            (long)Math.Round(begin.alpha + ((end.alpha - begin.alpha) * t)),
            (long)Math.Round(begin.red + ((end.red - begin.red) * t)),
            (long)Math.Round(begin.green + ((end.green - begin.green) * t)),
            (long)Math.Round(begin.blue + ((end.blue - begin.blue) * t))
        );
    }

    public int alpha => (int)((value >> 24) & 0xff);
    public int red => (int)((value >> 16) & 0xff);
    public int green => (int)((value >> 8) & 0xff);
    public int blue => (int)(value & 0xff);
    public double a => alpha / 255d;
    public double r => red / 255d;
    public double g => green / 255d;
    public double b => blue / 255d;
    public double opacity => a;

    public long toARGB32() => value;

    public Color withAlpha(long alpha) =>
        new((value & 0x00ffffffU) | ((uint)Math.Clamp(alpha, 0, 255) << 24));

    public Color withRed(long red) => fromARGB(alpha, red, green, blue);

    public Color withGreen(long green) => fromARGB(alpha, red, green, blue);

    public Color withBlue(long blue) => fromARGB(alpha, red, green, blue);

    public Color withOpacity(double opacity) =>
        withAlpha((long)Math.Round(Math.Clamp(opacity, 0, 1) * 255));

    public virtual Color withValues(
        double? alpha = null,
        double? red = null,
        double? green = null,
        double? blue = null,
        ColorSpace? colorSpace = null
    ) => new(alpha ?? a, red ?? r, green ?? g, blue ?? b, colorSpace ?? this.colorSpace);

    public virtual Color resolveFrom<TContext>(TContext context) => this;

    public double computeLuminance()
    {
        static double Linearize(int channel)
        {
            var component = channel / 255d;
            return component <= 0.03928
                ? component / 12.92
                : Math.Pow((component + 0.055) / 1.055, 2.4);
        }
        return (0.2126 * Linearize(red)) + (0.7152 * Linearize(green)) + (0.0722 * Linearize(blue));
    }

    public virtual bool Equals(Color? other) => other is not null && value == other.value;

    public override bool Equals(object? obj) => obj is Color other && Equals(other);

    public override int GetHashCode() => value.GetHashCode();

    public static bool operator ==(Color? left, Color? right) => Equals(left, right);

    public static bool operator !=(Color? left, Color? right) => !Equals(left, right);

    private static int ClampChannel(double value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 255);
}

public enum ColorSpace
{
    sRGB,
    extendedSRGB,
}

public enum PaintingStyle
{
    fill,
    stroke,
}

public enum StrokeCap
{
    butt,
    round,
    square,
}

public enum StrokeJoin
{
    miter,
    round,
    bevel,
}

public sealed class Paint
{
    internal Paint SnapshotForText() => (Paint)MemberwiseClone();

    public Color color { get; set; } = new(0xFF000000);

    public PaintingStyle style { get; set; } = PaintingStyle.fill;

    public double strokeWidth { get; set; }
    public StrokeCap strokeCap { get; set; } = StrokeCap.butt;
    public StrokeJoin strokeJoin { get; set; } = StrokeJoin.miter;
    public bool isAntiAlias { get; set; } = true;
    public BlendMode blendMode { get; set; } = BlendMode.srcOver;
    public Shader? shader { get; set; }
    public ColorFilter? colorFilter { get; set; }
    public MaskFilter? maskFilter { get; set; }
    public FilterQuality filterQuality { get; set; } = FilterQuality.none;
    public bool invertColors { get; set; }
}

public sealed class Path
{
    // One verb per command, its numbers in one array: building a path allocates no
    // object per command, and a painting snapshot shares the arrays (see SnapshotForPainting).
    private PathVerb[] _verbs = [];
    private double[] _values = [];
    private int _verbCount;
    private int _valueCount;
    private PathFillType _fillType;
    private readonly bool _paintingSnapshot;
    // Snapshots read the arrays only below their own counts. Appending writes past
    // them, so it may share the arrays; reset must leave them to the snapshots.
    private bool _storageShared;
    private Path? _snapshot;
    private IReadOnlyList<PathCommand>? _commands;

    public Path() { }

    private Path(Path source)
    {
        _verbs = source._verbs;
        _values = source._values;
        _verbCount = source._verbCount;
        _valueCount = source._valueCount;
        _fillType = source._fillType;
        _paintingSnapshot = true;
        source._storageShared = true;
    }

    internal bool IsPaintingSnapshot => _paintingSnapshot;
    internal int CommandCount => _verbCount;
    internal ReadOnlySpan<PathVerb> Verbs => _verbs.AsSpan(0, _verbCount);
    internal ReadOnlySpan<double> Values => _values.AsSpan(0, _valueCount);

    // A recording owns the geometry at draw time, like SkPicture/DlPath. Later
    // mutations of the caller's Path must not rewrite an already recorded frame.
    // The snapshot shares this path's arrays, and drawing an unchanged path again
    // returns the same snapshot.
    internal Path SnapshotForPainting()
    {
        if (_paintingSnapshot) return this;
        return _snapshot ??= new Path(this);
    }

    public IReadOnlyList<PathCommand> Commands => _commands ??= MaterializeCommands();

    private IReadOnlyList<PathCommand> MaterializeCommands()
    {
        var commands = new PathCommand[_verbCount];
        var at = 0;
        for (var i = 0; i < commands.Length; i++)
        {
            var verb = _verbs[i];
            var count = PathVerbs.ArgumentCount(verb);
            var arguments = Array.AsReadOnly(_values[at..(at + count)]);
            commands[i] = new(PathVerbs.Operation(verb), arguments);
            at += count;
        }
        return Array.AsReadOnly(commands);
    }

    private void EnsureMutable()
    {
        if (_paintingSnapshot)
        {
            throw new InvalidOperationException("A recorded path snapshot is immutable.");
        }
    }

    private void Changed()
    {
        _snapshot = null;
        _commands = null;
    }

    private void Append(PathVerb verb, ReadOnlySpan<double> values)
    {
        EnsureMutable();
        Changed();
        if (_verbCount == _verbs.Length) Array.Resize(ref _verbs, Math.Max(8, _verbs.Length * 2));
        if (_valueCount + values.Length > _values.Length)
        {
            var capacity = Math.Max(16, _values.Length * 2);
            Array.Resize(ref _values, Math.Max(_valueCount + values.Length, capacity));
        }
        _verbs[_verbCount++] = verb;
        values.CopyTo(_values.AsSpan(_valueCount));
        _valueCount += values.Length;
    }

    public void moveTo(double x, double y) => Append(PathVerb.MoveTo, [x, y]);

    public void lineTo(double x, double y) => Append(PathVerb.LineTo, [x, y]);

    public void close() => Append(PathVerb.Close, []);

    public PathFillType fillType
    {
        get => _fillType;
        set
        {
            EnsureMutable();
            if (_fillType == value) return;
            Changed();
            _fillType = value;
        }
    }

    public void reset()
    {
        EnsureMutable();
        Changed();
        if (_storageShared)
        {
            _verbs = [];
            _values = [];
            _storageShared = false;
        }
        _verbCount = 0;
        _valueCount = 0;
    }

    public void relativeMoveTo(double dx, double dy) => Append(PathVerb.RelativeMoveTo, [dx, dy]);

    public void relativeLineTo(double dx, double dy) => Append(PathVerb.RelativeLineTo, [dx, dy]);

    public void quadraticBezierTo(double x1, double y1, double x2, double y2) =>
        Append(PathVerb.QuadraticBezierTo, [x1, y1, x2, y2]);

    public void conicTo(double x1, double y1, double x2, double y2, double weight) =>
        Append(PathVerb.ConicTo, [x1, y1, x2, y2, weight]);

    public void cubicTo(double x1, double y1, double x2, double y2, double x3, double y3) =>
        Append(PathVerb.CubicTo, [x1, y1, x2, y2, x3, y3]);

    public void addRect(Rect rect) =>
        Append(PathVerb.AddRect, [rect.left, rect.top, rect.right, rect.bottom]);

    public void addOval(Rect oval) =>
        Append(PathVerb.AddOval, [oval.left, oval.top, oval.right, oval.bottom]);

    public void addArc(Rect oval, double startAngle, double sweepAngle) =>
        Append(
            PathVerb.AddArc,
            [oval.left, oval.top, oval.right, oval.bottom, startAngle, sweepAngle]
        );

    public void addRRect(RRect rrect) =>
        Append(
            PathVerb.AddRRect,
            [
                rrect.left,
                rrect.top,
                rrect.right,
                rrect.bottom,
                rrect.tlRadiusX,
                rrect.tlRadiusY,
                rrect.trRadiusX,
                rrect.trRadiusY,
                rrect.brRadiusX,
                rrect.brRadiusY,
                rrect.blRadiusX,
                rrect.blRadiusY,
            ]
        );

    public void addRSuperellipse(RSuperellipse rse) =>
        Append(
            PathVerb.AddRSuperellipse,
            [
                rse.outerRect.left,
                rse.outerRect.top,
                rse.outerRect.right,
                rse.outerRect.bottom,
                rse.tlRadiusX,
                rse.tlRadiusY,
                rse.trRadiusX,
                rse.trRadiusY,
                rse.brRadiusX,
                rse.brRadiusY,
                rse.blRadiusX,
                rse.blRadiusY,
            ]
        );

    public void addPolygon(IReadOnlyList<Offset> points, bool close)
    {
        foreach (var point in points)
        {
            lineTo(point.dx, point.dy);
        }

        if (close)
        {
            this.close();
        }
    }

    public void addPath(Path path, Offset offset, Matrix4? matrix4 = null)
    {
        EnsureMutable();
        AppendShifted(path, offset.dx, offset.dy);
    }

    public Path shift(Offset offset)
    {
        var shifted = new Path { _fillType = _fillType };
        shifted.AppendShifted(this, offset.dx, offset.dy);
        return shifted;
    }

    // Appends the commands of a path (this one included) moved by (dx, dy): absolute
    // points and the bounds of added shapes move, relative steps, radii and angles do not.
    private void AppendShifted(Path source, double dx, double dy)
    {
        var verbCount = source._verbCount;
        var valueCount = source._valueCount;
        if (verbCount == 0) return;
        Changed();
        if (_verbCount + verbCount > _verbs.Length)
        {
            Array.Resize(ref _verbs, Math.Max(_verbCount + verbCount, _verbs.Length * 2));
        }
        if (_valueCount + valueCount > _values.Length)
        {
            Array.Resize(ref _values, Math.Max(_valueCount + valueCount, _values.Length * 2));
        }
        // Copy before shifting: source may be this path, and its arrays may just have grown.
        Array.Copy(source._verbs, 0, _verbs, _verbCount, verbCount);
        Array.Copy(source._values, 0, _values, _valueCount, valueCount);
        if (dx != 0 || dy != 0)
        {
            var at = _valueCount;
            for (var i = _verbCount; i < _verbCount + verbCount; i++)
            {
                var verb = _verbs[i];
                var points = PathVerbs.ShiftedPoints(verb);
                for (var p = 0; p < points; p++)
                {
                    _values[at + (2 * p)] += dx;
                    _values[at + (2 * p) + 1] += dy;
                }
                at += PathVerbs.ArgumentCount(verb);
            }
        }
        _verbCount += verbCount;
        _valueCount += valueCount;
    }

    public Rect getBounds()
    {
        var left = double.PositiveInfinity;
        var top = double.PositiveInfinity;
        var right = double.NegativeInfinity;
        var bottom = double.NegativeInfinity;
        var any = false;
        var at = 0;
        for (var i = 0; i < _verbCount; i++)
        {
            var verb = _verbs[i];
            var points = verb switch
            {
                PathVerb.MoveTo or PathVerb.LineTo => 1,
                PathVerb.AddRect
                or PathVerb.AddOval
                or PathVerb.AddRRect
                or PathVerb.AddRSuperellipse => 2,
                _ => 0,
            };
            for (var p = 0; p < points; p++)
            {
                var x = _values[at + (2 * p)];
                var y = _values[at + (2 * p) + 1];
                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
                any = true;
            }
            at += PathVerbs.ArgumentCount(verb);
        }
        return any ? Rect.fromLTRB(left, top, right, bottom) : Rect.zero;
    }

    public void arcToPoint(
        Offset arcEnd,
        Radius? radius = null,
        double rotation = 0,
        bool largeArc = false,
        bool clockwise = true
    ) =>
        Append(
            PathVerb.ArcToPoint,
            [
                arcEnd.dx,
                arcEnd.dy,
                radius?.x ?? 0,
                radius?.y ?? 0,
                rotation,
                largeArc ? 1 : 0,
                clockwise ? 1 : 0,
            ]
        );

    public void arcTo(Rect oval, double startAngle, double sweepAngle, bool forceMoveTo) =>
        Append(
            PathVerb.ArcTo,
            [
                oval.left,
                oval.top,
                oval.right,
                oval.bottom,
                startAngle,
                sweepAngle,
                forceMoveTo ? 1 : 0,
            ]
        );

    public Path transform(IReadOnlyList<double> matrix4)
    {
        var result = new Path { _fillType = _fillType };
        result.AppendShifted(this, 0, 0);
        return result;
    }

    public bool contains(Offset point)
    {
        var matchCount = 0;
        var polygonMatch = false;
        var vertexCount = 0;
        double firstX = 0, firstY = 0, previousX = 0, previousY = 0;
        var at = 0;
        for (var i = 0; i < _verbCount; i++)
        {
            var verb = _verbs[i];
            var values = _values.AsSpan(at, PathVerbs.ArgumentCount(verb));
            at += values.Length;
            switch (verb)
            {
                case PathVerb.AddRect or PathVerb.AddRSuperellipse:
                    var bounds = new Rect(values[0], values[1], values[2], values[3]);
                    if (bounds.contains(point)) matchCount++;
                    break;
                case PathVerb.AddOval:
                    if (OvalContains(values, point)) matchCount++;
                    break;
                case PathVerb.AddRRect:
                    if (RoundedRectContains(values, point)) matchCount++;
                    break;
                case PathVerb.MoveTo or PathVerb.LineTo:
                    // Even-odd crossing over the polygon of all move/line points, closed
                    // from the last point back to the first.
                    var x = values[0];
                    var y = values[1];
                    if (vertexCount == 0)
                    {
                        firstX = x;
                        firstY = y;
                    }
                    else if (Crosses(x, y, previousX, previousY, point))
                    {
                        polygonMatch = !polygonMatch;
                    }
                    previousX = x;
                    previousY = y;
                    vertexCount++;
                    break;
            }
        }
        if (vertexCount >= 3)
        {
            if (Crosses(firstX, firstY, previousX, previousY, point)) polygonMatch = !polygonMatch;
        }
        else
        {
            polygonMatch = false;
        }
        matchCount += polygonMatch ? 1 : 0;
        return fillType == PathFillType.evenOdd ? (matchCount & 1) != 0 : matchCount != 0;
    }

    private static bool Crosses(double ax, double ay, double bx, double by, Offset point) =>
        (ay > point.dy) != (by > point.dy)
        && point.dx < ((bx - ax) * (point.dy - ay) / (by - ay)) + ax;

    private static bool OvalContains(ReadOnlySpan<double> values, Offset point)
    {
        var centerX = (values[0] + values[2]) / 2;
        var centerY = (values[1] + values[3]) / 2;
        var radiusX = Math.Abs(values[2] - values[0]) / 2;
        var radiusY = Math.Abs(values[3] - values[1]) / 2;
        if (radiusX == 0 || radiusY == 0)
        {
            return false;
        }

        var x = (point.dx - centerX) / radiusX;
        var y = (point.dy - centerY) / radiusY;
        return (x * x) + (y * y) <= 1;
    }

    private static bool RoundedRectContains(ReadOnlySpan<double> values, Offset point) =>
        new RRect(
            new Rect(values[0], values[1], values[2], values[3]),
            new Radius(values[4], values[5]),
            new Radius(values[6], values[7]),
            new Radius(values[8], values[9]),
            new Radius(values[10], values[11])
        ).contains(point);
}

internal enum PathVerb : byte
{
    MoveTo,
    LineTo,
    Close,
    RelativeMoveTo,
    RelativeLineTo,
    QuadraticBezierTo,
    ConicTo,
    CubicTo,
    AddRect,
    AddOval,
    AddArc,
    AddRRect,
    AddRSuperellipse,
    ArcToPoint,
    ArcTo,
}

internal static class PathVerbs
{
    internal static int ArgumentCount(PathVerb verb) => verb switch
    {
        PathVerb.Close => 0,
        PathVerb.MoveTo
        or PathVerb.LineTo
        or PathVerb.RelativeMoveTo
        or PathVerb.RelativeLineTo => 2,
        PathVerb.QuadraticBezierTo or PathVerb.AddRect or PathVerb.AddOval => 4,
        PathVerb.ConicTo => 5,
        PathVerb.CubicTo or PathVerb.AddArc => 6,
        PathVerb.ArcToPoint or PathVerb.ArcTo => 7,
        PathVerb.AddRRect or PathVerb.AddRSuperellipse => 12,
        _ => throw new ArgumentOutOfRangeException(nameof(verb)),
    };

    // How many leading (x, y) pairs are absolute positions that move with the path.
    internal static int ShiftedPoints(PathVerb verb) => verb switch
    {
        PathVerb.MoveTo or PathVerb.LineTo or PathVerb.ArcToPoint => 1,
        PathVerb.QuadraticBezierTo or PathVerb.ConicTo => 2,
        PathVerb.CubicTo => 3,
        PathVerb.AddRect or PathVerb.AddOval or PathVerb.AddArc or PathVerb.AddRRect
            or PathVerb.AddRSuperellipse or PathVerb.ArcTo => 2,
        _ => 0,
    };

    internal static string Operation(PathVerb verb) => verb switch
    {
        PathVerb.MoveTo => "moveTo",
        PathVerb.LineTo => "lineTo",
        PathVerb.Close => "close",
        PathVerb.RelativeMoveTo => "relativeMoveTo",
        PathVerb.RelativeLineTo => "relativeLineTo",
        PathVerb.QuadraticBezierTo => "quadraticBezierTo",
        PathVerb.ConicTo => "conicTo",
        PathVerb.CubicTo => "cubicTo",
        PathVerb.AddRect => "addRect",
        PathVerb.AddOval => "addOval",
        PathVerb.AddArc => "addArc",
        PathVerb.AddRRect => "addRRect",
        PathVerb.AddRSuperellipse => "addRSuperellipse",
        PathVerb.ArcToPoint => "arcToPoint",
        PathVerb.ArcTo => "arcTo",
        _ => throw new ArgumentOutOfRangeException(nameof(verb)),
    };
}

public sealed class SystemColorPalette
{
    public SystemColorValue accentColor { get; init; } = new(new Color(0xff6750a4));
    public SystemColorValue accentColorText { get; init; } = new(new Color(0xffffffff));
    public SystemColorValue canvas { get; init; } = new(new Color(0xfffffbfe));
    public SystemColorValue canvasText { get; init; } = new(new Color(0xff1c1b1f));
    public SystemColorValue buttonFace { get; init; } = new(null);
    public SystemColorValue buttonBorder { get; init; } = new(null);
    public SystemColorValue buttonText { get; init; } = new(null);
    public SystemColorValue field { get; init; } = new(null);
    public SystemColorValue fieldText { get; init; } = new(null);
}

public sealed record SystemColorValue(Color? value);

public static class SystemColor
{
    public static bool platformProvidesSystemColors => false;
    public static SystemColorPalette light { get; } = new();
    public static SystemColorPalette dark { get; } =
        new()
        {
            accentColor = new(new Color(0xffd0bcff)),
            accentColorText = new(new Color(0xff381e72)),
            canvas = new(new Color(0xff1c1b1f)),
            canvasText = new(new Color(0xffe6e1e5)),
        };
}

public sealed record PathCommand(string Operation, IReadOnlyList<double> Arguments)
{
    internal object? HostPayload { get; init; }
    // Only the recorder may certify that the numeric storage is closed. Public
    // Picture/PathCommand inputs still get a defensive copy at scene freeze.
    // A public record with-expression can replace Arguments. Bind the
    // certification to its exact storage rather than copying a boolean flag.
    internal IReadOnlyList<double>? ClosedArgumentStorage { get; init; }
    internal bool HasClosedArguments => ClosedArgumentStorage is not null
        && ReferenceEquals(Arguments, ClosedArgumentStorage);
}

public interface ISceneHostCapability
{
    GraphicsFeatureSupport Features => new("unknown", Reason: "The current renderer does not expose feature support.");
    void BindOwner(DorotiSceneOwner owner) { }
    void Submit(ulong viewId, DorotiSceneSubmission submission, DorotiUiInvocation invocation);
    /// <summary>Starts building a GPU effect's program without waiting for it, so the
    /// first frame that draws the effect does not wait for the GPU's compiler. The task
    /// completes once the effect can draw without that wait, and never faults: a compile
    /// error is still reported where the effect draws. A frame that draws the effect
    /// sooner skips it as if it had failed. To show something else meanwhile, draw that
    /// until the task completes. Hosts that build programs at once complete at once.</summary>
    Task PrepareGpuEffectAsync(GpuEffectProgram program) => Task.CompletedTask;
}

/// <summary>
/// Immutable hand-off from framework composition to a renderer. A null build
/// token means the scene was submitted outside a dispatcher frame and must not
/// be accepted as resize-exact by a resize-aware host.
/// </summary>
public sealed class DorotiSceneSubmission : IDisposable
{
    public DorotiSceneSubmission(Scene scene, DorotiSceneBuildToken? buildToken,
        DorotiFrameTransaction? frameTransaction = null)
    {
        Scene = DorotiFrozenScene.Capture(scene);
        BuildToken = buildToken;
        FrameTransaction = frameTransaction;
    }
    public DorotiFrozenScene Scene { get; }
    public DorotiSceneBuildToken? BuildToken { get; }
    public DorotiFrameTransaction? FrameTransaction { get; }
    public void Dispose() => Scene.Dispose();
}

public sealed class Scene : IDisposable
{
    private int _disposed;
    private readonly PlatformDispatcher? _owner = PlatformDispatcher.current;
    private readonly int _compositionThreadId = Environment.CurrentManagedThreadId;
    internal void ValidateFreezeOwner()
    {
        ObjectDisposedException.ThrowIf(debugDisposed, this);
        if (_compositionThreadId != Environment.CurrentManagedThreadId ||
            (_owner is not null && !ReferenceEquals(_owner, PlatformDispatcher.current)) ||
            (Owner is { } owner && _owner?.views.SingleOrDefault(view => view.viewId == viewId)?.SceneOwner != owner))
            throw new InvalidOperationException("Freeze a Scene on its composition owner before dispatching it to a consumer.");
    }

    public Scene(ulong viewId, IReadOnlyList<SceneCommand> commands)
        : this(viewId, commands?.ToArray() ?? throw new ArgumentNullException(nameof(commands))) { }

    private Scene(ulong viewId, SceneCommand[] ownedCommands)
    {
        this.viewId = viewId;
        Commands = Array.AsReadOnly(ownedCommands);
        Owner = SceneOwnerOf(_owner, viewId);
    }

    // A built SceneBuilder's store: nothing writes to it again.
    private Scene(SceneCommandStore builtCommands, ulong viewId)
    {
        this.viewId = viewId;
        Commands = builtCommands;
        Owner = SceneOwnerOf(_owner, viewId);
    }

    internal static Scene FromBuiltStore(ulong viewId, SceneCommandStore commands) =>
        new(commands ?? throw new ArgumentNullException(nameof(commands)), viewId);

    private static DorotiSceneOwner? SceneOwnerOf(PlatformDispatcher? dispatcher, ulong viewId)
    {
        if (dispatcher is null) return null;
        DorotiView? match = null;
        var views = dispatcher.views;
        for (var i = 0; i < views.Count; i++)
        {
            var view = views[i];
            if (view.viewId != viewId) continue;
            if (match is not null) throw new InvalidOperationException("Sequence contains more than one matching element");
            match = view;
        }
        return match?.SceneOwner;
    }

    public ulong viewId { get; }
    internal DorotiSceneOwner? Owner { get; }

    public IReadOnlyList<SceneCommand> Commands { get; }

    public bool debugDisposed => Volatile.Read(ref _disposed) != 0;

    public async Future<Image> toImage(long width, long height)
    {
        var capability = SnapshotCapability(width, height, out var invocation);
        return await capability.RasterizeSceneAsync(this, checked((int)width), checked((int)height), invocation);
    }

    public Image toImageSync(long width, long height)
    {
        var capability = SnapshotCapability(width, height, out var invocation);
        return capability.RasterizeScene(this, checked((int)width), checked((int)height), invocation);
    }

    private ISceneRasterizationHostCapability SnapshotCapability(long width, long height, out DorotiUiInvocation invocation)
    {
        ObjectDisposedException.ThrowIf(debugDisposed, this);
        if (width <= 0 || height <= 0 || width > int.MaxValue || height > int.MaxValue || width > (64L * 1024 * 1024 / 4) / height)
            throw new ArgumentOutOfRangeException(nameof(width), "Scene snapshot exceeds the 64 MiB RGBA admission limit.");
        invocation = DorotiUiInvocation.Managed("Doroti.Ui#Scene.toImage");
        if (_owner is not null && !ReferenceEquals(_owner, PlatformDispatcher.instance))
            throw new DorotiCapabilityException(DorotiCapabilityIds.GraphicsSceneSnapshot, viewId, invocation, "scene belongs to another dispatcher");
        var view = PlatformDispatcher.instance.views.SingleOrDefault(view => view.viewId == viewId)
            ?? throw new DorotiCapabilityException(DorotiCapabilityIds.GraphicsSceneSnapshot, viewId, invocation, "scene owner is closed or belongs to another dispatcher");
        return view.RequireCapability<ISceneRasterizationHostCapability>(DorotiCapabilityIds.GraphicsSceneSnapshot, invocation);
    }

    public void Dispose() => Interlocked.Exchange(ref _disposed, 1);

    public void dispose() => Dispose();
}

public sealed record SceneCommand(string Operation, object? Payload)
{
    internal object? HostPayload { get; init; }
    /// <summary>Typed retained scene traversal for provider composition. The submission owns the resource lease.</summary>
    public IReadOnlyList<SceneCommand>? RetainedCommands => (HostPayload as SceneRetainedPayload)?.Commands;
    public PlatformViewHandle? PlatformView => (HostPayload as ScenePlatformViewPayload)?.Handle;
}

internal sealed record ScenePicturePayload(
    long SnapshotIdentity,
    Offset Offset,
    IReadOnlyList<PathCommand> Commands,
    Rect? CanvasBounds,
    bool IsComplexHint,
    bool WillChangeHint
)
{
    // State-only recordings around composited children have no pixels. Grouped blends
    // and unknown operations remain drawing because they may affect the destination.
    internal bool HasDrawing => Commands.Any(command => command.Operation is not (
        "save" or "restore" or "translate" or "scale" or "rotate" or "skew" or "transform"
        or "clipRect" or "clipRRect" or "clipRSuperellipse" or "clipPath"));
}

internal sealed record SceneOffsetPayload(double Dx, double Dy);

internal sealed record SceneClipRectPayload(Rect Rect, Clip Behavior = Clip.antiAlias);

internal sealed record SceneClipRRectPayload(RRect RRect);

internal sealed record SceneClipRSuperellipsePayload(RSuperellipse RSuperellipse);

internal sealed record SceneClipPathPayload(Path Path);

internal sealed record SceneTransformPayload(IReadOnlyList<double> Matrix4);

internal sealed record SceneOpacityPayload(double Opacity, Offset Offset);

internal sealed record SceneColorFilterPayload(ColorFilterSnapshot Filter);

internal sealed record SceneImageFilterPayload(
    ImageFilterSnapshot Filter,
    Offset Offset,
    Rect? Bounds,
    object? CacheKey = null,
    long CacheGeneration = 0
);

internal sealed record SceneShaderMaskPayload(
    ShaderSnapshot Shader,
    Rect MaskRect,
    BlendMode BlendMode
);

internal sealed record SceneBackdropFilterPayload(
    ImageFilterSnapshot Filter,
    BlendMode BlendMode,
    object? BackdropId
);

internal sealed record SceneRetainedPayload(
    IReadOnlyList<SceneCommand> Commands,
    ulong ViewId,
    long Generation
);

internal sealed record CanvasSaveLayerPayload(Rect? Bounds, PaintSnapshot Paint);

internal sealed record CanvasPathPayload(Path Path, PaintSnapshot Paint);

internal sealed record CanvasRectPayload(Rect Rect, PaintSnapshot Paint);

internal sealed record CanvasRRectPayload(RRect RRect, PaintSnapshot Paint);

internal sealed record CanvasRSuperellipsePayload(RSuperellipse RSuperellipse, PaintSnapshot Paint);

internal sealed record CanvasDRRectPayload(RRect Outer, RRect Inner, PaintSnapshot Paint);

internal sealed record CanvasClipRRectPayload(RRect RRect, bool DoAntiAlias = true);

internal sealed record CanvasClipRSuperellipsePayload(
    RSuperellipse RSuperellipse,
    bool DoAntiAlias
);

internal sealed record CanvasClipPathPayload(Path Path, bool DoAntiAlias = true);

internal sealed record CanvasImagePayload(
    Image Image,
    Rect Source,
    Rect Destination,
    PaintSnapshot Paint
);

internal sealed record CanvasImageNinePayload(
    Image Image,
    Rect Center,
    Rect Destination,
    PaintSnapshot Paint
);

internal sealed record CanvasParagraphPayload(Paragraph Paragraph, Offset Offset);

internal sealed record CanvasShadowPayload(
    Path Path,
    Color Color,
    double Elevation,
    bool TransparentOccluder
);

internal sealed record CanvasCirclePayload(Offset Center, double Radius, PaintSnapshot Paint);

internal sealed record CanvasLinePayload(Offset Start, Offset End, PaintSnapshot Paint);

internal sealed record CanvasPointsPayload(
    PointMode PointMode,
    IReadOnlyList<Offset> Points,
    PaintSnapshot Paint
);

internal sealed record CanvasOvalPayload(Rect Rect, PaintSnapshot Paint);

internal sealed record CanvasArcPayload(
    Rect Rect,
    double StartAngle,
    double SweepAngle,
    bool UseCenter,
    PaintSnapshot Paint
);

internal sealed record CanvasColorPayload(Color Color, BlendMode BlendMode);

internal sealed record PaintSnapshot(
    Color Color,
    PaintingStyle Style,
    double StrokeWidth,
    StrokeCap StrokeCap,
    StrokeJoin StrokeJoin,
    bool IsAntiAlias,
    BlendMode BlendMode,
    ShaderSnapshot? Shader,
    ColorFilterSnapshot? ColorFilter,
    MaskFilter? MaskFilter,
    FilterQuality FilterQuality,
    bool InvertColors
)
{
    internal static PaintSnapshot Capture(Paint paint)
    {
        ArgumentNullException.ThrowIfNull(paint);
        return new(
            paint.color,
            paint.style,
            paint.strokeWidth,
            paint.strokeCap,
            paint.strokeJoin,
            paint.isAntiAlias,
            paint.blendMode,
            paint.shader is null ? null : ShaderSnapshot.Capture(paint.shader),
            paint.colorFilter is null ? null : ColorFilterSnapshot.Capture(paint.colorFilter),
            paint.maskFilter,
            paint.filterQuality,
            paint.invertColors
        );
    }
}

internal abstract record ShaderSnapshot
{
    internal static ShaderSnapshot Capture(Shader shader) =>
        shader switch
        {
            Gradient gradient => GradientShaderSnapshot.Closed(
                new GradientShaderSnapshot(
                    gradient.begin,
                    gradient.end,
                    gradient.center,
                    gradient.radius,
                    gradient.focal,
                    gradient.focalRadius,
                    gradient.startAngle,
                    gradient.endAngle,
                    gradient.tileMode,
                    Array.AsReadOnly(gradient.colors.ToArray()),
                    Array.AsReadOnly(gradient.colorStops.ToArray()),
                    gradient.matrix4 is null ? null : Array.AsReadOnly(gradient.matrix4.ToArray())
                )
            ),
            ImageShader image => new ImageShaderSnapshot(
                image.image,
                image.tmx,
                image.tmy,
                Array.AsReadOnly(image.matrix4.storage.ToArray()),
                image.filterQuality
            ),
            FragmentShader fragment => new FragmentShaderSnapshot(fragment.CaptureState()),
            _ => new UnsupportedShaderSnapshot(shader.GetType().FullName ?? shader.GetType().Name),
        };
}

internal sealed record GradientShaderSnapshot(
    Offset? Begin,
    Offset? End,
    Offset? Center,
    double Radius,
    Offset? Focal,
    double FocalRadius,
    double StartAngle,
    double EndAngle,
    TileMode TileMode,
    IReadOnlyList<Color> Colors,
    IReadOnlyList<double> Stops,
    IReadOnlyList<double>? Matrix4
) : ShaderSnapshot
{
    // Certifies that the lists are this snapshot's own copies, so freezing a scene
    // need not copy them (nor the picture around them) again every frame. Bound to
    // the exact lists, like PathCommand.ClosedArgumentStorage: a with-expression
    // that swaps one keeps the old reference here, and the match fails.
    private (IReadOnlyList<Color>, IReadOnlyList<double>, IReadOnlyList<double>?)? _closedLists;

    internal bool HasClosedLists =>
        _closedLists is var (colors, stops, matrix4)
        && ReferenceEquals(colors, Colors)
        && ReferenceEquals(stops, Stops)
        && ReferenceEquals(matrix4, Matrix4);

    /// <summary>Marks a snapshot whose lists were just copied for it.</summary>
    internal static GradientShaderSnapshot Closed(GradientShaderSnapshot copied) =>
        copied with { _closedLists = (copied.Colors, copied.Stops, copied.Matrix4) };
}

internal sealed record ImageShaderSnapshot(
    Image Image,
    TileMode TileModeX,
    TileMode TileModeY,
    IReadOnlyList<double> Matrix4,
    FilterQuality? FilterQuality
) : ShaderSnapshot;

internal sealed record FragmentShaderSnapshot(FragmentShaderState State) : ShaderSnapshot;

internal sealed record UnsupportedShaderSnapshot(string Family) : ShaderSnapshot;

internal sealed record ColorFilterSnapshot(
    ColorFilterKind Kind,
    Color? Color,
    BlendMode BlendMode,
    IReadOnlyList<double>? Matrix
)
{
    internal static ColorFilterSnapshot Capture(ColorFilter filter) =>
        new(
            filter.kind,
            filter.color,
            filter.blendMode,
            filter.matrixValues is null ? null : Array.AsReadOnly(filter.matrixValues.ToArray())
        );
}

internal sealed record ImageFilterSnapshot(
    double SigmaX,
    double SigmaY,
    TileMode TileMode,
    Rect? Bounds,
    ImageFilterSnapshot? Outer,
    ImageFilterSnapshot? Inner,
    ColorFilterSnapshot? ColorFilter,
    IReadOnlyList<double>? Matrix4,
    FilterQuality FilterQuality,
    ShaderSnapshot? Shader,
    PlatformEffectStyle? PlatformEffectIntent = null,
    ImageFilterMorphology? Morphology = null,
    double RadiusX = 0,
    double RadiusY = 0,
    VariableBlurSettings? VariableBlur = null
)
{
    internal static ImageFilterSnapshot Capture(ImageFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.shader is not null)
        {
            return new(
                0,
                0,
                TileMode.clamp,
                null,
                null,
                null,
                null,
                null,
                filter.filterQuality,
                ShaderSnapshot.Capture(filter.shader)
            );
        }

        return new(
            filter.sigmaX,
            filter.sigmaY,
            filter.tileMode,
            filter.bounds,
            filter.outer is null ? null : Capture(filter.outer),
            filter.inner is null ? null : Capture(filter.inner),
            filter.colorFilter is null ? null : ColorFilterSnapshot.Capture(filter.colorFilter),
            filter.matrix4 is null ? null : Array.AsReadOnly(filter.matrix4.ToArray()),
            filter.filterQuality,
            null,
            filter.PlatformEffectIntent,
            filter.morphology,
            filter.radiusX,
            filter.radiusY,
            filter.VariableBlur
        );
    }
}

internal interface IDorotiImageHandle
{
    object StorageIdentity => this;
    IDorotiImageHandle Clone();

    ValueTask<ByteData> ReadBytesAsync(ImageByteFormat format) =>
        ValueTask.FromException<ByteData>(
            new NotSupportedException($"Image readback for {format} is unavailable.")
        );

    void Release();
}

public sealed record RetainedResourceDiagnostics(
    long EngineLayersCreated,
    long EngineLayersDisposed,
    long ActiveEngineLayers,
    long RetainedSnapshots,
    long RetainedReuses
);

public class EngineLayer : IDisposable
{
    private static long _created;
    private static long _disposedCount;
    private static long _active;
    private static long _retainedSnapshots;
    private static long _retainedReuses;
    private int _disposed;

    public EngineLayer()
    {
        Interlocked.Increment(ref _created);
        Interlocked.Increment(ref _active);
    }

    internal string? Operation { get; set; }

    // The layer's commands from its last pop. Until the layer outlives the frame
    // that built it they are a run of that frame's SceneCommandStore (Store is
    // set), so building a layer copies nothing; after that they are its own
    // array (OwnCommands), copied out once. See SceneCommandStore.
    internal SceneCommand[]? OwnCommands;
    internal SceneCommandStore? Store;
    internal int StoreStart;
    internal int StoreCount;
    internal EngineLayer? StorePrevious;
    internal EngineLayer? StoreNext;
    internal bool HasRetainedCommands => OwnCommands is not null || Store is not null;

    internal ulong OwnerViewId { get; set; }
    public ulong ownerViewId => OwnerViewId;
    internal long Generation { get; set; }
    public long debugGeneration => Generation;
    public bool debugDisposed => Volatile.Read(ref _disposed) != 0;
    public static RetainedResourceDiagnostics debugResourceDiagnostics =>
        new(
            Interlocked.Read(ref _created),
            Interlocked.Read(ref _disposedCount),
            Interlocked.Read(ref _active),
            Interlocked.Read(ref _retainedSnapshots),
            Interlocked.Read(ref _retainedReuses)
        );

    internal static void RecordSnapshot() => Interlocked.Increment(ref _retainedSnapshots);

    internal static void RecordReuse() => Interlocked.Increment(ref _retainedReuses);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // A run in a store stays listed there until the store is released; the
        // release skips disposed layers. Only the builder's thread edits that list.
        OwnCommands = null;
        Interlocked.Increment(ref _disposedCount);
        Interlocked.Decrement(ref _active);
    }

    public void dispose() => Dispose();
}

public sealed class OffsetEngineLayer : EngineLayer;

public sealed class ClipRectEngineLayer : EngineLayer;

public sealed class ClipRRectEngineLayer : EngineLayer;

public sealed class ClipRSuperellipseEngineLayer : EngineLayer;

public sealed class ClipPathEngineLayer : EngineLayer;

public sealed class ColorFilterEngineLayer : EngineLayer;

public sealed class ImageFilterEngineLayer : EngineLayer;
public sealed class GpuEffectEngineLayer : EngineLayer;

public sealed class TransformEngineLayer : EngineLayer;

public sealed class OpacityEngineLayer : EngineLayer;

public sealed class ShaderMaskEngineLayer : EngineLayer;

public sealed class BackdropFilterEngineLayer : EngineLayer;

/// <summary>
/// The commands of one SceneBuilder, and once built, of its Scene. A layer the
/// builder pops keeps its run of them (EngineLayer.Store) instead of a copy,
/// so a layer built again every frame copies nothing. A run holds the whole
/// store alive, though: every picture of that frame, including ones later
/// frames replace. So a layer that outlives its frame gets its own copy once,
/// before a later frame refers to it: when it is reused (addRetained), or,
/// if it is neither reused nor built again (an offstage subtree, a child of a
/// reused layer), when a later builder that rebuilt or reused another layer of
/// this store is built (Release). Built, its commands never change, so any
/// thread may read them; its list of layers is edited only on the builders' thread.
/// </summary>
internal sealed class SceneCommandStore : IList<SceneCommand>, IReadOnlyList<SceneCommand>
{
    // Size of the last store built on this thread, to size the next one.
    [ThreadStatic]
    private static int _lastCount;
    private SceneCommand[] _items;
    private int _count;
    private EngineLayer? _firstLayer;

    internal SceneCommandStore() =>
        _items = new SceneCommand[Math.Min(_lastCount + (_lastCount >> 3), 1 << 16) + 16];

    private SceneCommandStore(SceneCommandStore source)
    {
        _items = new SceneCommand[Math.Max(source._count * 2, 16)];
        Array.Copy(source._items, _items, source._count);
        _count = source._count;
    }

    public int Count => _count;

    public SceneCommand this[int index] =>
        (uint)index < (uint)_count ? _items[index] : throw new ArgumentOutOfRangeException(nameof(index));

    internal void Add(SceneCommand command)
    {
        if (_count == _items.Length) Array.Resize(ref _items, _items.Length * 2);
        _items[_count++] = command;
    }

    internal void MarkBuilt() => _lastCount = _count;

    // For a builder written to again after build: its scene keeps this store.
    internal SceneCommandStore CopyForWriting() => new(this);

    /// <summary>Makes commands [start, start + count) the layer's.</summary>
    internal void Attach(EngineLayer layer, int start, int count)
    {
        layer.Store?.Unlink(layer);
        layer.OwnCommands = null;
        layer.Store = this;
        layer.StoreStart = start;
        layer.StoreCount = count;
        layer.StoreNext = _firstLayer;
        if (_firstLayer is not null) _firstLayer.StorePrevious = layer;
        _firstLayer = layer;
    }

    /// <summary>The layer's commands, copied out of its store if they are still a run of one.</summary>
    internal static SceneCommand[] OwnCommandsOf(EngineLayer layer)
    {
        if (layer.Store is { } store)
        {
            layer.OwnCommands = store._items.AsSpan(layer.StoreStart, layer.StoreCount).ToArray();
            store.Unlink(layer);
        }
        return layer.OwnCommands ?? throw new InvalidOperationException("The engine layer has no commands.");
    }

    /// <summary>Copies out the runs that live layers still keep in this store.</summary>
    internal void Release()
    {
        while (_firstLayer is { } layer)
        {
            if (layer.debugDisposed) Unlink(layer);
            else OwnCommandsOf(layer);
        }
    }

    private void Unlink(EngineLayer layer)
    {
        if (layer.StorePrevious is { } previous) previous.StoreNext = layer.StoreNext;
        else _firstLayer = layer.StoreNext;
        if (layer.StoreNext is { } next) next.StorePrevious = layer.StorePrevious;
        layer.StorePrevious = null;
        layer.StoreNext = null;
        layer.Store = null;
    }

    public bool IsReadOnly => true;

    public int IndexOf(SceneCommand item) => Array.IndexOf(_items, item, 0, _count);

    public bool Contains(SceneCommand item) => IndexOf(item) >= 0;

    public void CopyTo(SceneCommand[] array, int arrayIndex) => Array.Copy(_items, 0, array, arrayIndex, _count);

    public IEnumerator<SceneCommand> GetEnumerator()
    {
        for (var i = 0; i < _count; i++) yield return _items[i];
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    SceneCommand IList<SceneCommand>.this[int index]
    {
        get => this[index];
        set => throw new NotSupportedException();
    }

    void ICollection<SceneCommand>.Add(SceneCommand item) => throw new NotSupportedException();

    void ICollection<SceneCommand>.Clear() => throw new NotSupportedException();

    bool ICollection<SceneCommand>.Remove(SceneCommand item) => throw new NotSupportedException();

    void IList<SceneCommand>.Insert(int index, SceneCommand item) => throw new NotSupportedException();

    void IList<SceneCommand>.RemoveAt(int index) => throw new NotSupportedException();
}

public sealed class SceneBuilder
{
    private static long _nextRetainedGeneration;
    // A command record is immutable and pop has no payload, so all pops share one.
    private static readonly SceneCommand PopCommand = new("pop", null);
    private readonly ulong _viewId;
    private SceneCommandStore _commands = new();
    private bool _built;
    // Earlier stores that had runs of layers this builder rebuilt or reused.
    // Their other layers are copied out when this builder is built.
    private SceneCommandStore? _earlier;
    private List<SceneCommandStore>? _moreEarlier;
    private readonly Stack<(EngineLayer Layer, int Start)> _scopes = [];

    public SceneBuilder(ulong viewId = 0) => _viewId = viewId;

    private void Add(SceneCommand command)
    {
        if (_built)
        {
            _commands = _commands.CopyForWriting();
            _built = false;
        }
        _commands.Add(command);
    }

    private void NoteEarlierStore(EngineLayer layer)
    {
        if (layer.Store is not { } store || ReferenceEquals(store, _commands) || ReferenceEquals(store, _earlier))
            return;
        if (_earlier is null)
        {
            _earlier = store;
            return;
        }
        _moreEarlier ??= [];
        if (!_moreEarlier.Contains(store)) _moreEarlier.Add(store);
    }

    public void addPicture(Offset offset, IReadOnlyList<PathCommand> picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        using var recording = new Picture(picture);
        AddPicture(offset, recording, null, false, false);
    }

    public void addPicture(
        Offset offset,
        Picture picture,
        bool isComplexHint = false,
        bool willChangeHint = false
    ) => AddPicture(offset, picture, null, isComplexHint, willChangeHint);

    public void addPicture(
        Offset offset,
        Picture picture,
        Rect canvasBounds,
        bool isComplexHint = false,
        bool willChangeHint = false
    ) => AddPicture(offset, picture, canvasBounds, isComplexHint, willChangeHint);

    private void AddPicture(
        Offset offset,
        Picture picture,
        Rect? canvasBounds,
        bool isComplexHint,
        bool willChangeHint
    )
    {
        ArgumentNullException.ThrowIfNull(picture);
        ObjectDisposedException.ThrowIf(picture.debugDisposed, picture);
        var commands = picture.Commands;
        Add(
            new SceneCommand(
                "picture",
                new
                {
                    offset,
                    picture = commands,
                    isComplexHint,
                    willChangeHint,
                }
            )
            {
                // Picture is a Dart-side handle whose dispose may run as soon as a
                // replacement layer is built. The scene owns the immutable command
                // snapshot so raster/replay never observes that handle's lifetime.
                HostPayload = new ScenePicturePayload(
                    picture.SnapshotIdentity,
                    offset,
                    commands,
                    canvasBounds,
                    isComplexHint,
                    willChangeHint
                ),
            }
        );
    }

    public OffsetEngineLayer pushOffset(double dx, double dy, OffsetEngineLayer? oldLayer = null) =>
        Push(oldLayer, "offset", new { dx, dy }, new SceneOffsetPayload(dx, dy));

    public ClipRectEngineLayer pushClipRect(
        Rect rect,
        Clip clipBehavior = Clip.antiAlias,
        ClipRectEngineLayer? oldLayer = null
    ) =>
        Push(
            oldLayer,
            "clipRect",
            new { rect, clipBehavior },
            new SceneClipRectPayload(rect, clipBehavior)
        );

    public ClipRRectEngineLayer pushClipRRect(
        RRect rrect,
        Clip clipBehavior = Clip.antiAlias,
        ClipRRectEngineLayer? oldLayer = null
    ) => Push(oldLayer, "clipRRect", new { rrect, clipBehavior }, new SceneClipRRectPayload(rrect));

    public ClipRSuperellipseEngineLayer pushClipRSuperellipse(
        RSuperellipse rse,
        Clip clipBehavior = Clip.antiAlias,
        ClipRSuperellipseEngineLayer? oldLayer = null
    ) =>
        Push(
            oldLayer,
            "clipRSuperellipse",
            new { rse, clipBehavior },
            new SceneClipRSuperellipsePayload(rse)
        );

    public ClipPathEngineLayer pushClipPath(
        Path path,
        Clip clipBehavior = Clip.antiAlias,
        ClipPathEngineLayer? oldLayer = null
    ) =>
        Push(
            oldLayer,
            "clipPath",
            new { path, clipBehavior },
            new SceneClipPathPayload(path.SnapshotForPainting())
        );

    public ColorFilterEngineLayer pushColorFilter(
        ColorFilter filter,
        ColorFilterEngineLayer? oldLayer = null
    ) =>
        Push(
            oldLayer,
            "colorFilter",
            filter,
            new SceneColorFilterPayload(ColorFilterSnapshot.Capture(filter))
        );

    public ImageFilterEngineLayer pushImageFilter(
        ImageFilter filter,
        Offset offset = default,
        ImageFilterEngineLayer? oldLayer = null,
        Rect? bounds = null,
        object? cacheKey = null,
        long cacheGeneration = 0
    ) =>
        Push(
            oldLayer,
            "imageFilter",
            new
            {
                filter,
                offset,
                bounds,
            },
            new SceneImageFilterPayload(
                ImageFilterSnapshot.Capture(filter),
                offset,
                bounds,
                cacheKey,
                cacheGeneration
            )
        );

    public GpuEffectEngineLayer pushGpuEffect(GpuEffectProgram program, GpuEffectParameters parameters,
        Rect bounds, Offset offset = default, GpuEffectEngineLayer? oldLayer = null, bool isBackdrop = false) =>
        Push(oldLayer, "gpuEffect", new { program.AssetId, program.ContentHash, bounds, offset, isBackdrop },
            new SceneGpuEffectPayload(program, parameters, offset, bounds, isBackdrop));

    public TransformEngineLayer pushTransform(
        IReadOnlyList<double> matrix4,
        TransformEngineLayer? oldLayer = null
    ) =>
        Push(
            oldLayer,
            "transform",
            matrix4,
            new SceneTransformPayload(Array.AsReadOnly(matrix4.ToArray()))
        );

    public OpacityEngineLayer pushOpacity(
        long alpha,
        Offset offset = default,
        OpacityEngineLayer? oldLayer = null
    ) =>
        Push(
            oldLayer,
            "opacity",
            new { alpha, offset },
            new SceneOpacityPayload(Math.Clamp(alpha, 0, 255) / 255d, offset)
        );

    public ShaderMaskEngineLayer pushShaderMask(
        Shader shader,
        Rect maskRect,
        BlendMode blendMode,
        ShaderMaskEngineLayer? oldLayer = null
    ) =>
        Push(
            oldLayer,
            "shaderMask",
            new
            {
                shader,
                maskRect,
                blendMode,
            },
            new SceneShaderMaskPayload(ShaderSnapshot.Capture(shader), maskRect, blendMode)
        );

    public BackdropFilterEngineLayer pushBackdropFilter(
        ImageFilter filter,
        BlendMode blendMode = BlendMode.srcOver,
        BackdropFilterEngineLayer? oldLayer = null,
        object? backdropId = null
    ) =>
        Push(
            oldLayer,
            "backdropFilter",
            new
            {
                filter,
                blendMode,
                backdropId,
            },
            new SceneBackdropFilterPayload(
                ImageFilterSnapshot.Capture(filter),
                blendMode,
                backdropId
            )
        );

    public void pop()
    {
        if (_scopes.Count == 0)
        {
            throw new InvalidOperationException("SceneBuilder pop is unbalanced.");
        }

        Add(PopCommand);
        var (layer, start) = _scopes.Pop();
        // No copy: the layer keeps its run of this builder's commands.
        _commands.Attach(layer, start, _commands.Count - start);
        layer.Generation = Interlocked.Increment(ref _nextRetainedGeneration);
        EngineLayer.RecordSnapshot();
    }

    public void addRetained(EngineLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ObjectDisposedException.ThrowIf(layer.debugDisposed, layer);
        if (!layer.HasRetainedCommands || layer.OwnerViewId != _viewId)
        {
            throw new InvalidOperationException(
                "A retained layer must be complete and owned by the same Flutter view."
            );
        }

        NoteEarlierStore(layer);
        // Reused, the layer has outlived the frame that built it: from here on
        // it holds its own commands, and this frame does not refer to that one.
        var commands = SceneCommandStore.OwnCommandsOf(layer);
        Add(
            new SceneCommand("retained", layer)
            {
                HostPayload = new SceneRetainedPayload(
                    commands,
                    layer.OwnerViewId,
                    layer.Generation
                ),
            }
        );
        EngineLayer.RecordReuse();
    }

    public void addPerformanceOverlay(long enabledOptions, Rect bounds) =>
        Add(new("performanceOverlay", new { enabledOptions, bounds }));

    public void addPlatformView(
        long viewId,
        Offset offset = default,
        double width = 0,
        double height = 0
    )
    {
        var invocation = DorotiUiInvocation.Managed("Doroti.Ui#SceneBuilder.addPlatformView");
        var host = PlatformDispatcher
            .instance.GetView(_viewId, invocation)
            .RequireCapability<IPlatformViewHostCapability>(
                DorotiCapabilityIds.PlatformViews,
                invocation
            );
        addPlatformView(host.Resolve(viewId), offset, width, height);
    }

    public void addPlatformView(
        PlatformViewHandle handle,
        Offset offset = default,
        double width = 0,
        double height = 0
    )
    {
        if (handle.OwnerViewId != _viewId || handle.InstanceGeneration <= 0)
        {
            throw new InvalidOperationException("PlatformView scene owner/generation is invalid.");
        }

        var bounds = Rect.fromLTWH(offset.dx, offset.dy, width, height);
        new PlatformViewPlacement(
            handle,
            bounds,
            PlatformViewTransform.Identity,
            null,
            0
        ).Validate();
        var payload = new ScenePlatformViewPayload(handle, bounds);
        Add(new("platformView", payload) { HostPayload = payload });
    }

    public void addInputShield(Rect bounds, bool debug = false)
    {
        new PlatformViewPlacement(
            default,
            bounds,
            PlatformViewTransform.Identity,
            null,
            0
        ).Validate();
        var payload = new SceneInputShieldPayload(bounds, debug);
        Add(new("inputShield", payload) { HostPayload = payload });
    }

    public void addTexture(
        long textureId,
        Offset offset = default,
        double width = 0,
        double height = 0,
        bool freeze = false,
        FilterQuality filterQuality = FilterQuality.low
    )
    {
        var bounds = Rect.fromLTWH(offset.dx, offset.dy, width, height);
        if (!bounds.isFinite || width < 0 || height < 0)
            throw new ArgumentOutOfRangeException(
                nameof(width),
                "Texture bounds must be finite and nonnegative."
            );
        if (!Enum.IsDefined(filterQuality))
            throw new ArgumentOutOfRangeException(nameof(filterQuality));
        var payload = new SceneTexturePayload(textureId, bounds, freeze, filterQuality);
        Add(new SceneCommand("texture", payload) { HostPayload = payload });
    }

    private T Push<T>(T? oldLayer, string operation, object? payload, object? hostPayload = null)
        where T : EngineLayer, new()
    {
        if (oldLayer is not null) NoteEarlierStore(oldLayer);
        var layer =
            oldLayer is { debugDisposed: false } && oldLayer.Operation == operation
                ? oldLayer
                : new T();
        layer.Operation = operation;
        layer.OwnerViewId = _viewId;
        var start = _commands.Count;
        Add(new SceneCommand(operation, payload) { HostPayload = hostPayload });
        _scopes.Push((layer, start));
        return layer;
    }

    public Scene build()
    {
        if (_scopes.Count != 0)
        {
            throw new InvalidOperationException(
                $"SceneBuilder has {_scopes.Count} unclosed effect scope(s)."
            );
        }

        _built = true;
        _commands.MarkBuilt();
        // Layers of earlier frames that this one neither rebuilt nor reused get
        // their own commands now, so they stop holding those frames alive.
        _earlier?.Release();
        _earlier = null;
        if (_moreEarlier is not null)
        {
            foreach (var store in _moreEarlier) store.Release();
            _moreEarlier = null;
        }
        return Scene.FromBuiltStore(_viewId, _commands);
    }
}

public class Canvas
{
    private readonly List<PathCommand> _commands;
    private int _saveCount = 1;

    protected Canvas() => _commands = [];

    public Canvas(List<PathCommand> commands) =>
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));

    // The canvas's own commands own their numbers from the start, so ending the
    // recording has nothing to copy (see Picture.FromOwnedCommands).
    private void Record(
        string operation,
        ReadOnlySpan<double> arguments,
        object? hostPayload = null
    )
    {
        var closed = arguments.IsEmpty
            ? System.Collections.ObjectModel.ReadOnlyCollection<double>.Empty
            : Array.AsReadOnly(arguments.ToArray());
        _commands.Add(
            new PathCommand(operation, closed)
            {
                HostPayload = hostPayload,
                ClosedArgumentStorage = closed,
            }
        );
    }

    public void drawPath(Path path, Paint paint)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(paint);
        Record(
            "drawPath",
            [path.CommandCount, paint.color.value, paint.strokeWidth],
            new CanvasPathPayload(path.SnapshotForPainting(), PaintSnapshot.Capture(paint))
        );
    }

    public Canvas(PictureRecorder recorder, Rect? cullRect = null)
        : this(recorder.commands) { }

    public virtual object? noSuchMethod(Invocation invocation) =>
        throw new MissingMethodException(
            $"Canvas does not implement the requested invocation: {invocation}."
        );

    public void save()
    {
        _saveCount++;
        Record("save", []);
    }

    public void restore()
    {
        if (_saveCount > 1)
        {
            _saveCount--;
        }
        Record("restore", []);
    }

    public void saveLayer(Rect? bounds, Paint paint)
    {
        _saveCount++;
        Record("saveLayer", [], new CanvasSaveLayerPayload(bounds, PaintSnapshot.Capture(paint)));
    }

    public long getSaveCount() => _saveCount;

    public void translate(double dx, double dy) => Record("translate", [dx, dy]);

    public void scale(double sx, double? sy = null) => Record("scale", [sx, sy ?? sx]);

    public void rotate(double radians) => Record("rotate", [radians]);

    public void skew(double sx, double sy) => Record("skew", [sx, sy]);

    public void transform(IReadOnlyList<double> matrix4) =>
        Record("transform", matrix4 as double[] ?? matrix4.ToArray());

    public void clipRect(Rect rect, Clip clipBehavior = Clip.antiAlias) =>
        Record(
            "clipRect",
            [rect.left, rect.top, rect.right, rect.bottom, clipBehavior == Clip.hardEdge ? 0 : 1]
        );

    public void clipRect(Rect rect, ClipOp clipOp, bool doAntiAlias = true) =>
        Record(
            "clipRect",
            [rect.left, rect.top, rect.right, rect.bottom, (double)clipOp, doAntiAlias ? 1 : 0]
        );

    public void clipRect(Rect rect, bool doAntiAlias) =>
        Record("clipRect", [rect.left, rect.top, rect.right, rect.bottom, doAntiAlias ? 1 : 0]);

    public void clipRRect(RRect rrect, bool doAntiAlias = true) =>
        Record(
            "clipRRect",
            [rrect.left, rrect.top, rrect.right, rrect.bottom],
            new CanvasClipRRectPayload(rrect, doAntiAlias)
        );

    public void clipRSuperellipse(RSuperellipse rse, bool doAntiAlias = true) =>
        Record(
            "clipRSuperellipse",
            [rse.outerRect.left, rse.outerRect.top, rse.outerRect.right, rse.outerRect.bottom],
            new CanvasClipRSuperellipsePayload(rse, doAntiAlias)
        );

    public void clipPath(Path path, bool doAntiAlias = true) =>
        Record(
            "clipPath",
            [path.CommandCount],
            new CanvasClipPathPayload(path.SnapshotForPainting(), doAntiAlias)
        );

    public void drawRect(Rect rect, Paint paint) =>
        Record(
            "drawRect",
            [rect.left, rect.top, rect.right, rect.bottom, paint.color.value],
            new CanvasRectPayload(rect, PaintSnapshot.Capture(paint))
        );

    public void drawRRect(RRect rrect, Paint paint) =>
        Record(
            "drawRRect",
            [rrect.left, rrect.top, rrect.right, rrect.bottom],
            new CanvasRRectPayload(rrect, PaintSnapshot.Capture(paint))
        );

    public void drawRSuperellipse(RSuperellipse rse, Paint paint) =>
        Record(
            "drawRSuperellipse",
            [rse.outerRect.left, rse.outerRect.top, rse.outerRect.right, rse.outerRect.bottom],
            new CanvasRSuperellipsePayload(rse, PaintSnapshot.Capture(paint))
        );

    public void drawDRRect(RRect outer, RRect inner, Paint paint) =>
        Record(
            "drawDRRect",
            [
                outer.left,
                outer.top,
                outer.right,
                outer.bottom,
                inner.left,
                inner.top,
                inner.right,
                inner.bottom,
            ],
            new CanvasDRRectPayload(outer, inner, PaintSnapshot.Capture(paint))
        );

    public void drawCircle(Offset center, double radius, Paint paint) =>
        Record(
            "drawCircle",
            [center.dx, center.dy, radius],
            new CanvasCirclePayload(center, radius, PaintSnapshot.Capture(paint))
        );

    public void drawArc(
        Rect rect,
        double startAngle,
        double sweepAngle,
        bool useCenter,
        Paint paint
    ) =>
        Record(
            "drawArc",
            [
                rect.left,
                rect.top,
                rect.right,
                rect.bottom,
                startAngle,
                sweepAngle,
                useCenter ? 1 : 0,
            ],
            new CanvasArcPayload(
                rect,
                startAngle,
                sweepAngle,
                useCenter,
                PaintSnapshot.Capture(paint)
            )
        );

    public void drawLine(Offset point1, Offset point2, Paint paint) =>
        Record(
            "drawLine",
            [point1.dx, point1.dy, point2.dx, point2.dy],
            new CanvasLinePayload(point1, point2, PaintSnapshot.Capture(paint))
        );

    public void drawPaint(Paint paint) =>
        Record("drawPaint", [paint.color.value], PaintSnapshot.Capture(paint));

    public void drawShadow(Path path, Color color, double elevation, bool transparentOccluder) =>
        Record(
            "drawShadow",
            [path.CommandCount, color.value, elevation, transparentOccluder ? 1 : 0],
            new CanvasShadowPayload(
                path.SnapshotForPainting(),
                color,
                elevation,
                transparentOccluder
            )
        );

    public void drawColor(Color color, BlendMode blendMode) =>
        Record(
            "drawColor",
            [color.value, (double)blendMode],
            new CanvasColorPayload(color, blendMode)
        );

    public void drawImage(Image image, Offset offset, Paint paint) =>
        Record(
            "drawImage",
            [image.width, image.height, offset.dx, offset.dy],
            new CanvasImagePayload(
                image,
                Rect.fromLTWH(0, 0, image.width, image.height),
                Rect.fromLTWH(offset.dx, offset.dy, image.width, image.height),
                PaintSnapshot.Capture(paint)
            )
        );

    public void drawPicture(Picture picture) => _commands.AddRange(picture.Commands);

    public void drawPoints(PointMode pointMode, IReadOnlyList<Offset> points, Paint paint)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(paint);
        var capturedPoints = Array.AsReadOnly(points.ToArray());
        Record(
            "drawPoints",
            [(double)pointMode, capturedPoints.Count, paint.color.value],
            new CanvasPointsPayload(pointMode, capturedPoints, PaintSnapshot.Capture(paint))
        );
    }

    public void drawRawPoints(PointMode pointMode, IReadOnlyList<float> points, Paint paint)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(paint);
        if ((points.Count & 1) != 0)
        {
            throw new ArgumentException(
                "Raw point coordinates must contain x/y pairs.",
                nameof(points)
            );
        }

        var capturedPoints = Array.AsReadOnly(
            Enumerable
                .Range(0, points.Count / 2)
                .Select(index => new Offset(points[index * 2], points[(index * 2) + 1]))
                .ToArray()
        );
        Record(
            "drawRawPoints",
            [(double)pointMode, capturedPoints.Count, paint.color.value],
            new CanvasPointsPayload(pointMode, capturedPoints, PaintSnapshot.Capture(paint))
        );
    }

    public void drawVertices(Vertices vertices, BlendMode blendMode, Paint paint) =>
        Record("drawVertices", [(double)blendMode, paint.color.value]);

    public void drawAtlas(
        Image atlas,
        IReadOnlyList<RSTransform> transforms,
        IReadOnlyList<Rect> rects,
        IReadOnlyList<Color>? colors,
        BlendMode? blendMode,
        Rect? cullRect,
        Paint paint
    ) =>
        Record(
            "drawAtlas",
            [atlas.width, atlas.height, transforms.Count, rects.Count, colors?.Count ?? 0]
        );

    public void drawRawAtlas(
        Image atlas,
        IReadOnlyList<float> rstTransforms,
        IReadOnlyList<float> rects,
        IReadOnlyList<int>? colors,
        BlendMode? blendMode,
        Rect? cullRect,
        Paint paint
    ) =>
        Record(
            "drawRawAtlas",
            [atlas.width, atlas.height, rstTransforms.Count, rects.Count, colors?.Count ?? 0]
        );

    public void drawOval(Rect rect, Paint paint) =>
        Record(
            "drawOval",
            [rect.left, rect.top, rect.right, rect.bottom],
            new CanvasOvalPayload(rect, PaintSnapshot.Capture(paint))
        );

    public void drawImageRect(Image image, Rect src, Rect dst, Paint paint) =>
        Record(
            "drawImageRect",
            [
                image.width,
                image.height,
                src.left,
                src.top,
                src.right,
                src.bottom,
                dst.left,
                dst.top,
                dst.right,
                dst.bottom,
            ],
            new CanvasImagePayload(image, src, dst, PaintSnapshot.Capture(paint))
        );

    public void drawImageNine(Image image, Rect center, Rect dst, Paint paint) =>
        Record(
            "drawImageNine",
            [
                image.width,
                image.height,
                center.left,
                center.top,
                center.right,
                center.bottom,
                dst.left,
                dst.top,
                dst.right,
                dst.bottom,
            ],
            new CanvasImageNinePayload(image, center, dst, PaintSnapshot.Capture(paint))
        );

    public void drawParagraph(Paragraph paragraph, Offset offset) =>
        Record(
            "drawParagraph",
            [offset.dx, offset.dy, paragraph.width, paragraph.height],
            new CanvasParagraphPayload(paragraph.SnapshotForPainting(), offset)
        );
}

public interface IParagraphHostCapability
{
    Paragraph Layout(ParagraphRequest request, DorotiUiInvocation invocation);
}

public sealed record ParagraphRequest(
    string Text,
    double Width,
    string? FontFamily,
    double FontSize,
    long? MaxLines = null,
    Color? Color = null,
    double? Height = null,
    TextAlign? TextAlign = null,
    TextDirection? TextDirection = null,
    Locale? Locale = null,
    string? Ellipsis = null,
    IReadOnlyList<ParagraphTextRun>? TextRuns = null
)
{
    // ParagraphBuilder builds drawing state; TextPainter supplies the first
    // layout width afterwards. Hosts may avoid an otherwise discarded layout.
    internal bool DeferLayout { get; init; }
}

internal readonly record struct ParagraphHostLineSnapshot(
    int Start,
    int End,
    bool HardBreak,
    double Ascent,
    double Descent,
    double Height,
    double Width,
    double Left,
    double Baseline
)
{
    internal double Top => Baseline - Ascent;
}

internal readonly record struct ParagraphHostGraphemeSnapshot(
    int Start,
    int End,
    double Left,
    double Top,
    double Right,
    double Bottom,
    double StrutTop,
    double StrutBottom,
    TextDirection Direction,
    int LineIndex = 0
);

internal interface IParagraphHostLayout : IDisposable
{
    (double Width, ParagraphHostLayoutSnapshot Snapshot) Layout(double availableWidth);
}

internal sealed class ParagraphHostLayoutSnapshot
{
    private readonly int _textLength;
    private readonly StrongBox<Func<int, ReadOnlyMemory<ParagraphHostGraphemeSnapshot>>?> _lineGeometry;

    internal ParagraphHostLayoutSnapshot(double height, double alphabeticBaseline, double ideographicBaseline,
        double minIntrinsicWidth, double maxIntrinsicWidth, double longestLine, bool didExceedMaxLines,
        ParagraphHostLineSnapshot[] lines, Func<ReadOnlyMemory<ParagraphHostGraphemeSnapshot>> buildGraphemes,
        Func<int, ReadOnlyMemory<ParagraphHostGraphemeSnapshot>> buildLineGraphemes, int textLength,
        Lazy<int[]>? wordBoundaries, object? paintPayload)
    {
        Height = height;
        AlphabeticBaseline = alphabeticBaseline;
        IdeographicBaseline = ideographicBaseline;
        MinIntrinsicWidth = minIntrinsicWidth;
        MaxIntrinsicWidth = maxIntrinsicWidth;
        LongestLine = longestLine;
        DidExceedMaxLines = didExceedMaxLines;
        ValidateLines(lines, textLength);
        Lines = lines;
        WordBoundaries = wordBoundaries;
        PaintPayload = paintPayload;
        _textLength = textLength;
        var lineCount = lines.Length;
        var lineGeometry = new StrongBox<Func<int, ReadOnlyMemory<ParagraphHostGraphemeSnapshot>>?>(buildLineGraphemes);
        _lineGeometry = lineGeometry;
        Graphemes = new(() =>
        {
            var geometry = ValidateGraphemes(buildGraphemes(), textLength, lineCount);
            // The materialized geometry can serve hits without the shaped cells.
            Volatile.Write(ref lineGeometry.Value, null);
            return geometry;
        });
    }

    internal double Height { get; }
    internal double AlphabeticBaseline { get; }
    internal double IdeographicBaseline { get; }
    internal double MinIntrinsicWidth { get; }
    internal double MaxIntrinsicWidth { get; }
    internal double LongestLine { get; }
    internal bool DidExceedMaxLines { get; }
    internal ParagraphHostLineSnapshot[] Lines { get; }
    internal Lazy<int[]>? WordBoundaries { get; }
    internal object? PaintPayload { get; }
    internal Lazy<ReadOnlyMemory<ParagraphHostGraphemeSnapshot>> Graphemes { get; }

    internal ReadOnlyMemory<ParagraphHostGraphemeSnapshot> GraphemesOnLine(int index)
    {
        var buildLine = Volatile.Read(ref _lineGeometry.Value);
        return buildLine is null ? Graphemes.Value : ValidateGraphemes(buildLine(index), _textLength, Lines.Length);
    }

    private static void ValidateLines(ReadOnlySpan<ParagraphHostLineSnapshot> lines, int textLength)
    {
        foreach (ref readonly var line in lines)
        {
            if (
                line.Start < 0
                || line.End < line.Start
                || line.End > textLength
                || !IsNonnegativeFinite(line.Ascent)
                || !IsNonnegativeFinite(line.Descent)
                || !IsNonnegativeFinite(line.Height)
                || !IsNonnegativeFinite(line.Width)
                || !double.IsFinite(line.Left)
                || !IsNonnegativeFinite(line.Baseline)
            )
            {
                throw new InvalidDataException("The host returned an invalid paragraph line snapshot.");
            }
        }
    }

    private static ReadOnlyMemory<ParagraphHostGraphemeSnapshot> ValidateGraphemes(
        ReadOnlyMemory<ParagraphHostGraphemeSnapshot> graphemes, int textLength, int lineCount)
    {
        var previousEnd = 0;
        foreach (ref readonly var grapheme in graphemes.Span)
        {
            if (
                grapheme.Start < previousEnd
                || grapheme.End <= grapheme.Start
                || grapheme.End > textLength
                || (uint)grapheme.LineIndex >= (uint)lineCount
                || !double.IsFinite(grapheme.Left)
                || !double.IsFinite(grapheme.Top)
                || !double.IsFinite(grapheme.Right)
                || !double.IsFinite(grapheme.Bottom)
                || grapheme.Right < grapheme.Left
                || grapheme.Bottom < grapheme.Top
                || !double.IsFinite(grapheme.StrutTop)
                || !double.IsFinite(grapheme.StrutBottom)
                || grapheme.StrutBottom < grapheme.StrutTop
            )
            {
                throw new InvalidDataException("The host returned an invalid paragraph grapheme snapshot.");
            }

            previousEnd = grapheme.End;
        }
        return graphemes;
    }

    private static bool IsNonnegativeFinite(double value) => double.IsFinite(value) && value >= 0;
}

public sealed class Paragraph : IDisposable
{
    private int _disposed;
    private double _naturalWidth;
    private double _lineHeight;
    private readonly long? _maxLines;
    private readonly int[] _graphemeStarts;
    private double[] _codeUnitAdvances;
    private IReadOnlyList<ParagraphHostLineSnapshot> _lines = [];
    private Lazy<ReadOnlyMemory<ParagraphHostGraphemeSnapshot>>? _hostGraphemes;
    private ReadOnlyMemory<ParagraphHostGraphemeSnapshot>? HostGraphemes => _hostGraphemes?.Value;
    private Lazy<int[]>? _hostWordBoundaries;
    private double? _hostMinIntrinsicWidth;
    private double? _hostMaxIntrinsicWidth;
    private double? _hostLongestLine;
    private double? _hostAlphabeticBaseline;
    private double? _hostIdeographicBaseline;

    private bool _paintingSnapshot;
    private IParagraphHostLayout? _hostLayout;
    private ParagraphHostLayoutSnapshot? _appliedHostLayout;
    internal object? HostPaintPayload { get; private set; }
    internal bool IsPaintingSnapshot => _paintingSnapshot;
    // The last snapshot, until layout, host layout or dispose changes this paragraph:
    // text repainted unchanged (under an animation, say) records the same snapshot.
    private Paragraph? _snapshot;
    internal Paragraph SnapshotForPainting()
    {
        // Canvas already closed this layout when it recorded the picture.
        // Re-freezing a retained picture must not copy runs/styles every frame.
        if (_paintingSnapshot) return this;
        if (_snapshot is { } current) return current;
        return _snapshot = CreatePaintingSnapshot();
    }

    private Paragraph CreatePaintingSnapshot()
    {
        // Layout replaces metrics/advance arrays. Keep the current line list
        // as well, so relayout/dispose of the public handle cannot change a
        // recorded Picture. No new font shaping or host call is necessary.
        var snapshot = (Paragraph)MemberwiseClone();
        snapshot._disposed = 0;
        snapshot._paintingSnapshot = true;
        snapshot._hostLayout = null;
        if (HostPaintPayload is not null)
        {
            // A picture needs the immutable paint payload. Keeping the lazy
            // editing geometry here would also pin the original shaped cells.
            snapshot._appliedHostLayout = null;
            snapshot._hostGraphemes = null;
            snapshot._hostWordBoundaries = null;
            return snapshot;
        }
        snapshot._lines = new List<ParagraphHostLineSnapshot>(_lines);
        snapshot.TextRuns = Array.AsReadOnly(
            TextRuns
                .Select(run => new ParagraphTextRun(run.Text, run.Style.SnapshotForPainting()))
                .ToArray()
        );
        return snapshot;
    }

    public Paragraph(
        string text,
        double width,
        double height,
        double fontSize = 14,
        long? maxLines = null,
        string? fontFamily = null,
        Color? color = null,
        IReadOnlyList<double>? codeUnitAdvances = null,
        IReadOnlyList<ParagraphTextRun>? textRuns = null
    )
        : this(text, width, height, fontSize, maxLines, fontFamily, color, codeUnitAdvances, textRuns, null)
    { }

    internal Paragraph(ParagraphRequest request, ParagraphTextRun[] runs, IParagraphHostLayout layout)
        : this(request.Text, 0, 0, request.FontSize, request.MaxLines, request.FontFamily, request.Color, null, runs, layout)
    { }

    private Paragraph(string text, double width, double height, double fontSize, long? maxLines,
        string? fontFamily, Color? color, IReadOnlyList<double>? codeUnitAdvances,
        IReadOnlyList<ParagraphTextRun>? textRuns, IParagraphHostLayout? layout)
    {
        this.text = text;
        this.fontSize = Math.Max(1, fontSize);
        this.fontFamily = fontFamily;
        this.color = color ?? new Color(0xFF000000);
        _hostLayout = layout;
        TextRuns = layout is null ? (textRuns ?? []).ToArray() : textRuns!;
        _graphemeStarts = layout is null ? System.Globalization.StringInfo.ParseCombiningCharacters(text) : [];
        _lineHeight = height > 0 ? height : this.fontSize * 1.2;
        _codeUnitAdvances =
            layout is not null ? [] :
            codeUnitAdvances is { Count: var count } && count == text.Length
                ? codeUnitAdvances.Select(value => Math.Max(0, value)).ToArray()
                : CreateFallbackAdvances(text, this.fontSize);
        _naturalWidth = layout is null ? ComputeNaturalWidth(text, _codeUnitAdvances) : 0;
        _maxLines = maxLines;
        this.width = width;
        this.height = height;
    }

    public string text { get; }
    public double fontSize { get; }
    public string? fontFamily { get; }
    public Color color { get; }
    public double width { get; private set; }
    public double height { get; private set; }
    public double minIntrinsicWidth => _hostMinIntrinsicWidth ?? ComputeMinIntrinsicWidth();
    public double maxIntrinsicWidth => _hostMaxIntrinsicWidth ?? _naturalWidth;
    public double longestLine => _hostLongestLine ?? Math.Min(_naturalWidth, width);
    public double alphabeticBaseline =>
        _hostAlphabeticBaseline ?? NativeAlphabeticBaseline ?? (_lineHeight * 0.8);
    public double ideographicBaseline => _hostIdeographicBaseline ?? _lineHeight;
    public bool didExceedMaxLines { get; private set; }
    public int numberOfLines { get; private set; }
    public bool debugDisposed => Volatile.Read(ref _disposed) != 0;
    internal TextDirection LayoutTextDirection { get; init; } = TextDirection.ltr;
    internal TextAlign LayoutTextAlign { get; init; } = TextAlign.start;
    internal IReadOnlyList<ParagraphTextRun> TextRuns { get; private set; }
    internal double? NativeAlphabeticBaseline { get; init; }
    internal IEnumerable<(int Start, int End, double Left, double Baseline)> PaintLines =>
        _lines.Select(line => (line.Start, line.End, line.Left, line.Baseline));

    internal double TextAdvance(int start, int end) => AdvanceBetween(start, end);

    public void layout(ParagraphConstraints constraints)
    {
        if (_paintingSnapshot) throw new InvalidOperationException("A recorded paragraph snapshot is immutable.");
        ObjectDisposedException.ThrowIf(debugDisposed, this);
        var availableWidth = constraints.width;
        if (double.IsNaN(availableWidth) || availableWidth < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(constraints),
                "Paragraph width must be nonnegative or positive infinity."
            );
        }

        if (_hostLayout is { } layoutHost)
        {
            var (placedWidth, snapshot) = layoutHost.Layout(availableWidth);
            ApplyHostLayout(placedWidth, snapshot);
            return;
        }

        _snapshot = null;
        _hostMinIntrinsicWidth = null;
        _hostMaxIntrinsicWidth = null;
        _hostLongestLine = null;
        _hostAlphabeticBaseline = null;
        _hostIdeographicBaseline = null;
        _hostGraphemes = null;
        _hostWordBoundaries = null;
        HostPaintPayload = null;
        width = double.IsFinite(availableWidth) ? Math.Max(0, availableWidth) : _naturalWidth;
        var lines = BuildLines(width);
        didExceedMaxLines = _maxLines.HasValue && lines.Count > _maxLines.Value;
        if (didExceedMaxLines)
        {
            var limit = checked((int)_maxLines!.Value);
            lines.RemoveRange(limit, lines.Count - limit);
        }
        _lines = lines;
        numberOfLines = lines.Count;
        var longest = 0.0;
        foreach (var line in lines) longest = Math.Max(longest, line.Width);
        _hostLongestLine = longest;
        // An empty paragraph still reserves the font's line height for its
        // caret. It has no glyphs or line-metrics entries, matching dart:ui.
        // A zero height collapses RenderEditable and clamps handle leaders to
        // the top of the caret when an empty field is long-pressed or cleared.
        height = (text.Length == 0 ? 1 : numberOfLines) * _lineHeight;
    }

    public List<TextBox> getBoxesForRange(
        long start,
        long end,
        BoxHeightStyle boxHeightStyle = BoxHeightStyle.tight,
        BoxWidthStyle boxWidthStyle = BoxWidthStyle.tight
    )
    {
        var clampedStart = Math.Clamp(checked((int)start), 0, text.Length);
        var clampedEnd = Math.Clamp(checked((int)end), clampedStart, text.Length);
        if (clampedStart == clampedEnd)
        {
            return [];
        }

        if (HostGraphemes is { } graphemes)
        {
            var useStrutHeight = boxHeightStyle == BoxHeightStyle.strut;
            var hostBoxes = new List<TextBox>();
            var values = graphemes.Span;
            for (var i = FirstHostGraphemeEndingAfter(values, clampedStart); i < values.Length; i++)
            {
                var value = values[i];
                if (value.Start >= clampedEnd) break;
                hostBoxes.Add(new(value.Left, useStrutHeight ? value.StrutTop : value.Top,
                    value.Right, useStrutHeight ? value.StrutBottom : value.Bottom, value.Direction));
            }
            return hostBoxes;
        }

        var boxes = new List<TextBox>();
        for (var line = 0; line < _lines.Count; line++)
        {
            var paragraphLine = _lines[line];
            var boxStart = Math.Max(clampedStart, paragraphLine.Start);
            var boxEnd = Math.Min(clampedEnd, paragraphLine.End);
            if (boxStart < boxEnd)
            {
                boxes.Add(
                    new TextBox(
                        paragraphLine.Left + AdvanceBetween(paragraphLine.Start, boxStart),
                        paragraphLine.Top,
                        paragraphLine.Left + AdvanceBetween(paragraphLine.Start, boxEnd),
                        paragraphLine.Top + paragraphLine.Height,
                        LayoutTextDirection
                    )
                );
            }
            // A hard break occupies a zero-width box on the line it terminates,
            // including an empty line. TextPainter uses this box for its caret.
            if (paragraphLine.HardBreak && clampedStart <= paragraphLine.End && clampedEnd > paragraphLine.End)
            {
                var lineEndX = paragraphLine.Left + paragraphLine.Width;
                boxes.Add(new TextBox(lineEndX, paragraphLine.Top, lineEndX,
                    paragraphLine.Top + paragraphLine.Height, LayoutTextDirection));
            }
        }

        return boxes;
    }

    public List<TextBox> getBoxesForPlaceholders() => [];

    public TextPosition getPositionForOffset(Offset offset)
    {
        var lineIndex = LineIndexAtY(offset.dy);
        if (lineIndex < 0) return new TextPosition(0);

        var line = _lines[lineIndex];
        if (GraphemesOnLine(lineIndex) is { } graphemes)
        {
            if (ClosestGrapheme(graphemes.Span, offset, lineIndex) is not { } glyph)
                return new TextPosition(line.Start);
            if (line.HardBreak && glyph.Start == line.End)
                return new TextPosition(glyph.Start);
            var afterMidpoint = offset.dx >= (glyph.Left + glyph.Right) / 2;
            var atEnd = afterMidpoint == (glyph.Direction == TextDirection.ltr);
            return atEnd
                ? new TextPosition(glyph.End, TextAffinity.upstream)
                : new TextPosition(glyph.Start);
        }
        var x = Math.Max(0, offset.dx - line.Left);
        var currentX = 0.0;
        for (var index = line.Start; index < line.End; index = NextClusterEnd(index))
        {
            var clusterEnd = NextClusterEnd(index);
            var advance = AdvanceBetween(index, clusterEnd);
            if (x < currentX + (advance / 2))
            {
                return new TextPosition(index);
            }

            currentX += advance;
        }
        // At a soft wrap the same UTF-16 offset also starts the next line.
        // A hit on this line's trailing side must keep the caret on this line.
        return new TextPosition(line.End, !line.HardBreak && line.End < text.Length
            ? TextAffinity.upstream
            : TextAffinity.downstream);
    }

    public TextRange getWordBoundary(TextPosition position)
    {
        var offset = Math.Clamp(checked((int)position.offset), 0, text.Length);
        if (offset == text.Length)
        {
            if (offset == 0 || char.IsWhiteSpace(text[offset - 1]))
            {
                return new TextRange(offset, offset);
            }

            offset--;
        }

        if (_hostWordBoundaries?.Value is { } boundaries)
        {
            var index = Array.BinarySearch(boundaries, offset);
            if (index < 0) index = ~index - 1;
            return new TextRange(boundaries[index], boundaries[index + 1]);
        }

        // Boundaries describe the character at offset, including whitespace.
        // Returning the preceding word at a space makes forward word movement
        // return the current caret offset forever. Keep hard breaks separate so
        // movement can still stop at a line boundary.
        static int BoundaryClass(char value) =>
            value switch
            {
                '\r' or '\n' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029' => 2,
                _ => char.IsWhiteSpace(value) ? 1 : 0,
            };
        var boundaryClass = BoundaryClass(text[offset]);
        if (boundaryClass == 2)
        {
            return new TextRange(offset, offset + 1);
        }

        var start = offset;
        var end = offset + 1;
        while (start > 0 && BoundaryClass(text[start - 1]) == boundaryClass)
        {
            start--;
        }

        while (end < text.Length && BoundaryClass(text[end]) == boundaryClass)
        {
            end++;
        }

        return new TextRange(start, end);
    }

    public TextRange getLineBoundary(TextPosition position)
    {
        var offset = Math.Clamp(checked((int)position.offset), 0, text.Length);
        if (position.affinity == TextAffinity.downstream)
        {
            for (var i = _lines.Count - 1; i >= 0; i--)
            {
                var next = _lines[i];
                if (next.Start == offset) return new TextRange(next.Start, next.End);
            }
        }
        var line = FindLine(offset);
        return line is null ? TextRange.empty : new TextRange(line.Value.Start, line.Value.End);
    }

    public List<LineMetrics> computeLineMetrics()
    {
        var metrics = new List<LineMetrics>(numberOfLines);
        for (var line = 0; line < numberOfLines; line++)
        {
            var paragraphLine = _lines[line];
            metrics.Add(
                new LineMetrics(
                    hardBreak: paragraphLine.HardBreak,
                    ascent: paragraphLine.Ascent,
                    descent: paragraphLine.Descent,
                    unscaledAscent: paragraphLine.Ascent,
                    height: paragraphLine.Height,
                    width: paragraphLine.Width,
                    left: paragraphLine.Left,
                    baseline: paragraphLine.Baseline,
                    lineNumber: line
                )
            );
        }
        return metrics;
    }

    public LineMetrics? getLineMetricsAt(long lineNumber) =>
        lineNumber >= 0 && lineNumber < numberOfLines
            ? computeLineMetrics()[checked((int)lineNumber)]
            : null;

    public GlyphInfo? getGlyphInfoAt(long codeUnitOffset)
    {
        if (codeUnitOffset < 0 || codeUnitOffset >= text.Length)
        {
            return null;
        }
        var offset = checked((int)codeUnitOffset);
        if (HostGraphemes is { } graphemes)
        {
            var values = graphemes.Span;
            var index = FirstHostGraphemeEndingAfter(values, offset);
            return index < values.Length && values[index].Start <= offset ? ToGlyphInfo(values[index]) : null;
        }
        var clusterStart = ClusterStart(offset);
        var clusterEnd = NextClusterEnd(clusterStart);
        var lineIndex = FindLineIndex(clusterStart);
        if (lineIndex < 0)
        {
            return null;
        }

        var line = _lines[lineIndex];
        var left = line.Left + AdvanceBetween(line.Start, clusterStart);
        var advance = line.HardBreak && clusterStart == line.End
            ? 0
            : AdvanceBetween(clusterStart, clusterEnd);
        return new GlyphInfo(
            Rect.fromLTWH(left, line.Top, advance, line.Height),
            new TextRange(clusterStart, clusterEnd),
            LayoutTextDirection
        );
    }

    public GlyphInfo? getClosestGlyphInfoForOffset(Offset offset)
    {
        var line = LineIndexAtY(offset.dy);
        if (line >= 0 && GraphemesOnLine(line) is { } graphemes)
        {
            return ClosestGrapheme(graphemes.Span, offset, line) is { } glyph
                ? ToGlyphInfo(glyph)
                : null;
        }

        if (text.Length == 0)
        {
            return null;
        }
        var position = getPositionForOffset(offset);
        return getGlyphInfoAt(Math.Min(position.offset, text.Length - 1));
    }

    internal SemanticsTextGeometry? CaptureHostTextGeometry(long revision, Offset paintOffset)
    {
        if (HostGraphemes is not { } graphemes) return null;

        var hasPosition = double.IsFinite(paintOffset.dx) && double.IsFinite(paintOffset.dy);
        var runs = hasPosition ? new SemanticsTextRun[graphemes.Length] : [];
        var boundaries = new List<int>(graphemes.Length + 1) { 0 };
        var clusters = graphemes.Span;
        for (var i = 0; i < clusters.Length; i++)
        {
            ref readonly var cluster = ref clusters[i];
            AppendUnplacedBoundaries(cluster.Start);
            boundaries.Add(cluster.End);
            if (hasPosition)
            {
                var line = _lines[cluster.LineIndex];
                var bounds = new Rect(cluster.Left, cluster.Top, cluster.Right, cluster.Bottom).shift(paintOffset);
                runs[i] = new(cluster.Start, cluster.End, bounds, line.Start, line.End, cluster.Direction);
            }
        }
        AppendUnplacedBoundaries(text.Length);
        return new SemanticsTextGeometry(text, revision, boundaries.ToArray(), runs);

        // Truncated or otherwise unplaced source text still has logical boundaries.
        void AppendUnplacedBoundaries(int end)
        {
            for (var start = boundaries[^1]; start < end; )
            {
                start += System.Globalization.StringInfo.GetNextTextElementLength(text.AsSpan(start, end - start));
                boundaries.Add(start);
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Interlocked.Exchange(ref _hostLayout, null)?.Dispose();
        _appliedHostLayout = null;
        HostPaintPayload = null;
        _snapshot = null;
    }

    public void dispose() => Dispose();

    private void ApplyHostLayout(double placedWidth, ParagraphHostLayoutSnapshot snapshot)
    {
        ObjectDisposedException.ThrowIf(debugDisposed, this);
        if (!IsNonnegativeFinite(placedWidth))
            throw new InvalidDataException("The host returned a non-finite or negative paragraph width.");
        if (ReferenceEquals(_appliedHostLayout, snapshot))
        {
            if (width != placedWidth) _snapshot = null;
            width = placedWidth;
            return;
        }
        _snapshot = null;
        if (
            !IsNonnegativeFinite(snapshot.Height)
            || !IsNonnegativeFinite(snapshot.AlphabeticBaseline)
            || !IsNonnegativeFinite(snapshot.IdeographicBaseline)
            || !IsNonnegativeFinite(snapshot.MinIntrinsicWidth)
            || !IsNonnegativeFinite(snapshot.MaxIntrinsicWidth)
            || !IsNonnegativeFinite(snapshot.LongestLine)
        )
        {
            throw new InvalidDataException(
                "The host returned non-finite or negative paragraph geometry."
            );
        }

        var lines = snapshot.Lines;
        width = placedWidth;
        height = snapshot.Height;
        _naturalWidth = snapshot.MaxIntrinsicWidth;
        if (lines.Length != 0)
        {
            _lineHeight = lines[0].Height;
        }

        _lines = lines;
        _hostGraphemes = snapshot.Graphemes;
        _hostWordBoundaries = snapshot.WordBoundaries;
        HostPaintPayload = snapshot.PaintPayload;
        _hostMinIntrinsicWidth = snapshot.MinIntrinsicWidth;
        _hostMaxIntrinsicWidth = snapshot.MaxIntrinsicWidth;
        _hostLongestLine = snapshot.LongestLine;
        _hostAlphabeticBaseline = snapshot.AlphabeticBaseline;
        _hostIdeographicBaseline = snapshot.IdeographicBaseline;
        didExceedMaxLines = snapshot.DidExceedMaxLines;
        numberOfLines = lines.Length;
        _appliedHostLayout = snapshot;
    }

    private static bool IsNonnegativeFinite(double value) => double.IsFinite(value) && value >= 0;

    private ReadOnlyMemory<ParagraphHostGraphemeSnapshot>? GraphemesOnLine(int lineIndex)
    {
        if (_appliedHostLayout?.GraphemesOnLine(lineIndex) is { Length: > 0 } line) return line;
        // A trailing empty line still uses the host's caret path when earlier
        // lines contain graphemes. A synthetic-only ellipsis uses line affinity.
        if (HostGraphemes is { Length: > 0 } full) return full;
        return default;
    }

    private int LineIndexAtY(double y)
    {
        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            if (y < line.Top + line.Height) return i;
        }
        return _lines.Count - 1;
    }

    private static ParagraphHostGraphemeSnapshot? ClosestGrapheme(
        ReadOnlySpan<ParagraphHostGraphemeSnapshot> graphemes,
        Offset offset,
        int lineIndex
    )
    {
        ParagraphHostGraphemeSnapshot? closest = null;
        var closestDistance = double.PositiveInfinity;
        foreach (ref readonly var grapheme in graphemes)
        {
            if (grapheme.LineIndex < lineIndex) continue;
            if (grapheme.LineIndex > lineIndex) break;
            var distance = Math.Max(grapheme.Left - offset.dx, Math.Max(0, offset.dx - grapheme.Right));
            if (distance < closestDistance)
            {
                closest = grapheme;
                closestDistance = distance;
            }
        }
        return closest;
    }

    private static int FirstHostGraphemeEndingAfter(ReadOnlySpan<ParagraphHostGraphemeSnapshot> graphemes, int offset)
    {
        var low = 0;
        var high = graphemes.Length;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (graphemes[middle].End <= offset) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    private static GlyphInfo ToGlyphInfo(ParagraphHostGraphemeSnapshot grapheme) =>
        new(
            Rect.fromLTRB(grapheme.Left, grapheme.Top, grapheme.Right, grapheme.Bottom),
            new TextRange(grapheme.Start, grapheme.End),
            grapheme.Direction
        );

    private static double[] CreateFallbackAdvances(string text, double fontSize)
    {
        var advances = new double[text.Length];
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsLowSurrogate(text[index]))
            {
                continue;
            }

            var isWide = text[index] >= 0x2E80 || char.IsHighSurrogate(text[index]);
            advances[index] = fontSize * (isWide ? 1.0 : 0.55);
        }
        return advances;
    }

    private static double ComputeNaturalWidth(string text, IReadOnlyList<double> advances)
    {
        var longest = 0.0;
        var current = 0.0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\n')
            {
                longest = Math.Max(longest, current);
                current = 0;
            }
            else
            {
                current += advances[index];
            }
        }
        return Math.Max(longest, current);
    }

    private double ComputeMinIntrinsicWidth()
    {
        var longest = 0.0;
        var current = 0.0;
        for (var index = 0; index < text.Length; index++)
        {
            if (IsWrapSpace(text[index]) || text[index] == '\n')
            {
                longest = Math.Max(longest, current);
                current = 0;
            }
            else
            {
                current += _codeUnitAdvances[index];
            }
        }
        return Math.Max(longest, current);
    }

    private static bool IsWrapSpace(char value) =>
        char.IsWhiteSpace(value) && value is not ('\u00a0' or '\u2007' or '\u202f' or '\n');

    private List<ParagraphHostLineSnapshot> BuildLines(double availableWidth)
    {
        if (text.Length == 0)
        {
            return [];
        }

        var lines = new List<ParagraphHostLineSnapshot>();
        var lineStart = 0;
        var lineWidth = 0.0;
        var visibleWidth = 0.0;
        var lastBreak = 0;
        var widthAtBreak = 0.0;
        var wordWidth = 0.0;
        for (var cluster = 0; cluster < _graphemeStarts.Length; cluster++)
        {
            var index = _graphemeStarts[cluster];
            var end = cluster + 1 < _graphemeStarts.Length ? _graphemeStarts[cluster + 1] : text.Length;
            if (text[end - 1] == '\n')
            {
                lines.Add(CreateFallbackLine(lineStart, index, visibleWidth, true, lines.Count));
                lineStart = end;
                lineWidth = visibleWidth = wordWidth = 0;
                continue;
            }

            var advance = AdvanceBetween(index, end);
            // Keep separators in the source range for editing, but let them hang
            // outside the visible line. Non-breaking spaces stay inside the word.
            if (IsWrapSpace(text[index]))
            {
                lineWidth += advance;
                lastBreak = end;
                widthAtBreak = visibleWidth;
                wordWidth = 0;
                continue;
            }
            if (lastBreak > lineStart && lineWidth + advance > availableWidth)
            {
                lines.Add(CreateFallbackLine(lineStart, lastBreak, widthAtBreak, false, lines.Count));
                lineStart = lastBreak;
                lineWidth = visibleWidth = wordWidth;
            }
            // A word wider than the entire line can still break between graphemes.
            if (index > lineStart && lineWidth + advance > availableWidth)
            {
                lines.Add(CreateFallbackLine(lineStart, index, visibleWidth, false, lines.Count));
                lineStart = index;
                lineWidth = wordWidth = 0;
            }
            wordWidth += advance;
            lineWidth += advance;
            visibleWidth = lineWidth;
        }
        lines.Add(CreateFallbackLine(lineStart, text.Length, visibleWidth, false, lines.Count));
        return lines;
    }

    private ParagraphHostLineSnapshot CreateFallbackLine(
        int start,
        int end,
        double lineWidth,
        bool hardBreak,
        int lineNumber
    )
    {
        var ascent = NativeAlphabeticBaseline ?? (_lineHeight * 0.8);
        var align = LayoutTextAlign switch
        {
            TextAlign.start => LayoutTextDirection == TextDirection.rtl
                ? TextAlign.right
                : TextAlign.left,
            TextAlign.end => LayoutTextDirection == TextDirection.rtl
                ? TextAlign.left
                : TextAlign.right,
            _ => LayoutTextAlign,
        };
        var left =
            align == TextAlign.center ? (width - lineWidth) / 2
            : align == TextAlign.right ? width - lineWidth
            : 0;
        return new(
            start,
            end,
            hardBreak,
            ascent,
            _lineHeight - ascent,
            _lineHeight,
            lineWidth,
            left,
            (lineNumber * _lineHeight) + ascent
        );
    }

    private double AdvanceBetween(int start, int end)
    {
        var result = 0.0;
        for (var index = start; index < end; index++)
        {
            result += _codeUnitAdvances[index];
        }

        return result;
    }

    private int ClusterStart(int offset)
    {
        if (_graphemeStarts.Length == 0)
        {
            return 0;
        }

        var index = Array.BinarySearch(_graphemeStarts, offset);
        if (index >= 0)
        {
            return _graphemeStarts[index];
        }

        index = ~index;
        return _graphemeStarts[Math.Max(0, index - 1)];
    }

    private int NextClusterEnd(int start)
    {
        if (_graphemeStarts.Length == 0)
        {
            return text.Length;
        }

        var index = Array.BinarySearch(_graphemeStarts, start);
        index = index >= 0 ? index + 1 : ~index;
        return index < _graphemeStarts.Length ? _graphemeStarts[index] : text.Length;
    }

    private int FindLineIndex(int offset)
    {
        for (var index = 0; index < _lines.Count; index++)
        {
            var line = _lines[index];
            if (offset >= line.Start && (offset < line.End || (line.HardBreak && offset == line.End)))
            {
                return index;
            }
        }
        return -1;
    }

    private ParagraphHostLineSnapshot? FindLine(int offset)
    {
        foreach (var line in _lines)
        {
            if (offset >= line.Start && offset <= line.End)
            {
                return line;
            }
        }
        return _lines.Count == 0 ? null : _lines[^1];
    }
}

/// <summary>Owned scene pixels; sync support is explicit and never implemented by blocking an async GPU operation.</summary>
public interface ISceneRasterizationHostCapability
{
    ValueTask<Image> RasterizeSceneAsync(Scene scene, int width, int height, DorotiUiInvocation invocation, CancellationToken cancellationToken = default);
    Image RasterizeScene(Scene scene, int width, int height, DorotiUiInvocation invocation) =>
        throw new DorotiCapabilityException(DorotiCapabilityIds.GraphicsSceneSnapshot, scene.viewId, invocation, "synchronous scene snapshot is unsupported by this renderer");
}

public interface IImageHostCapability
{
    ValueTask<Image> DecodeAsync(
        ReadOnlyMemory<byte> bytes,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    );

    async ValueTask<Image> DecodeSizedAsync(
        ReadOnlyMemory<byte> bytes,
        Func<long, long, TargetImageSize?> targetSize,
        bool allowUpscaling,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    )
    {
        var image = await DecodeAsync(bytes, invocation, cancellationToken);
        try
        {
            var size = ImageDecodeSizing.Resolve(
                image.width,
                image.height,
                targetSize(image.width, image.height),
                allowUpscaling
            );
            if (size.Width == image.width && size.Height == image.height)
            {
                return image;
            }

            var recorder = new PictureRecorder();
            var canvas = new Canvas(recorder);
            canvas.drawImageRect(
                image,
                Rect.fromLTWH(0, 0, image.width, image.height),
                Rect.fromLTWH(0, 0, size.Width, size.Height),
                new Paint { filterQuality = FilterQuality.medium }
            );
            using var picture = recorder.endRecording();
            var resized = await RasterizeAsync(
                picture,
                size.Width,
                size.Height,
                invocation,
                cancellationToken
            );
            image.Dispose();
            return resized;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    /// <summary>Rasterizes at 1 logical unit per pixel onto transparent sRGB storage, independent of window DPR.</summary>
    ValueTask<Image> RasterizeAsync(
        Picture picture,
        int width,
        int height,
        DorotiUiInvocation invocation,
        CancellationToken cancellationToken = default
    ) =>
        ValueTask.FromException<Image>(
            new DorotiCapabilityException(
                DorotiCapabilityIds.GraphicsImage,
                null,
                invocation,
                "picture rasterization is not registered by the active host"
            )
        );
}

public static class ImageDecodeSizing
{
    public static (int Width, int Height) Resolve(
        int width,
        int height,
        TargetImageSize? requested,
        bool allowUpscaling
    )
    {
        if (width <= 0 || height <= 0 || requested?.width <= 0 || requested?.height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requested));
        }

        var targetWidth = requested?.width;
        var targetHeight = requested?.height;
        if (!allowUpscaling)
        {
            if (targetWidth is not null)
            {
                targetWidth = Math.Min(targetWidth.Value, width);
            }

            if (targetHeight is not null)
            {
                targetHeight = Math.Min(targetHeight.Value, height);
            }
        }
        targetWidth ??= targetHeight is null
            ? width
            : Math.Max(
                1,
                (long)
                    Math.Round(
                        (double)width * targetHeight.Value / height,
                        MidpointRounding.AwayFromZero
                    )
            );
        targetHeight ??= Math.Max(
            1,
            (long)
                Math.Round(
                    (double)height * targetWidth.Value / width,
                    MidpointRounding.AwayFromZero
                )
        );
        var result = (
            Width: checked((int)targetWidth.Value),
            Height: checked((int)targetHeight.Value)
        );
        if ((long)result.Width * result.Height > int.MaxValue / 4)
        {
            throw new ArgumentOutOfRangeException(nameof(requested));
        }

        return result;
    }
}

public sealed class Image : IDisposable
{
    private readonly object _gate = new();
    private SharedRelease _storage;
    private int _disposed;

    internal object? HostHandle { get; init; }

    public Image(ulong viewId, int width, int height, Action? release = null)
    {
        this.viewId = viewId;
        this.width = width;
        this.height = height;
        _storage = new(release);
    }

    public ulong viewId { get; }

    public int width { get; }

    public int height { get; }

    public bool debugDisposed => Volatile.Read(ref _disposed) != 0;

    public Image clone()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(debugDisposed, this);
            if (HostHandle is IDorotiImageHandle handle)
            {
                var clone = handle.Clone();
                return new(viewId, width, height, clone.Release) { HostHandle = clone };
            }
            return new(viewId, width, height) { HostHandle = HostHandle, _storage = _storage.Retain() };
        }
    }

    public bool isCloneOf(Image other) =>
        other is not null && ReferenceEquals(StorageIdentity, other.StorageIdentity);

    private object StorageIdentity => (HostHandle as IDorotiImageHandle)?.StorageIdentity ?? _storage;

    public static IReadOnlyList<string> debugGetOpenHandleStackTraces() => [];

    public async Future<ByteData?> toByteData(ImageByteFormat format = ImageByteFormat.rawRgba)
    {
        IDorotiImageHandle? lease;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(debugDisposed, this);
            if (!Enum.IsDefined(format))
            {
                throw new ArgumentOutOfRangeException(nameof(format));
            }

            lease = (HostHandle as IDorotiImageHandle)?.Clone();
        }
        if (lease is not null)
        {
            // Pin storage across an asynchronous host read even if the caller releases this handle.
            try
            {
                return await lease.ReadBytesAsync(format);
            }
            finally
            {
                lease.Release();
            }
        }
        throw new DorotiCapabilityException(
            DorotiCapabilityIds.GraphicsImage,
            viewId,
            DorotiUiInvocation.Managed("Doroti.Ui#Image.toByteData"),
            $"image encoding for {format} is not registered by the active host"
        );
    }

    public void dispose() => Dispose();

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed != 0) return;
            Volatile.Write(ref _disposed, 1);
        }
        _storage.Release();
    }

    private sealed class SharedRelease(Action? release)
    {
        private int _references = 1;
        public SharedRelease Retain() { Interlocked.Increment(ref _references); return this; }
        public void Release() { if (Interlocked.Decrement(ref _references) == 0) release?.Invoke(); }
    }
}

public enum ImageByteFormat
{
    rawRgba,
    rawStraightRgba,
    rawUnmodified,
    png,
}

[Flags]
public enum SemanticsAction : long
{
    none = 0,
    tap = 1L << 0,
    longPress = 1L << 1,
    scrollLeft = 1L << 2,
    scrollRight = 1L << 3,
    scrollUp = 1L << 4,
    scrollDown = 1L << 5,
    increase = 1L << 6,
    decrease = 1L << 7,
    showOnScreen = 1L << 8,
    moveCursorForwardByCharacter = 1L << 9,
    moveCursorBackwardByCharacter = 1L << 10,
    setSelection = 1L << 11,
    copy = 1L << 12,
    cut = 1L << 13,
    paste = 1L << 14,
    didGainAccessibilityFocus = 1L << 15,
    didLoseAccessibilityFocus = 1L << 16,
    customAction = 1L << 17,
    dismiss = 1L << 18,
    moveCursorForwardByWord = 1L << 19,
    moveCursorBackwardByWord = 1L << 20,
    setText = 1L << 21,
    focus = 1L << 22,
    scrollToOffset = 1L << 23,
    expand = 1L << 24,
    collapse = 1L << 25,
    scrollToTextRange = 1L << 26,
}

public enum SemanticsRole
{
    none,
    tab,
    tabBar,
    tabPanel,
    dialog,
    alertDialog,
    table,
    cell,
    row,
    columnHeader,
    dragHandle,
    spinButton,
    comboBox,
    menuBar,
    menu,
    menuItem,
    menuItemCheckbox,
    menuItemRadio,
    list,
    listItem,
    form,
    tooltip,
    loadingSpinner,
    progressBar,
    hotKey,
    radioGroup,
    status,
    alert,
    complementary,
    contentInfo,
    main,
    navigation,
    region,
}

public enum SemanticsInputType
{
    none,
    text,
    url,
    phone,
    search,
    email,
}

public enum SemanticsValidationResult
{
    none,
    valid,
    invalid,
}

public enum SemanticsHitTestBehavior
{
    defer,
    opaque,
    transparent,
}

public enum CheckedState
{
    none,
    isTrue,
    isFalse,
    mixed,
}

public enum Tristate
{
    none,
    isTrue,
    isFalse,
}

public static class TristateExtensions
{
    public static bool? toBoolOrNull(this Tristate value) =>
        value switch
        {
            Tristate.isTrue => true,
            Tristate.isFalse => false,
            _ => null,
        };

    public static bool hasConflict(this Tristate value, Tristate other) =>
        value != Tristate.none && other != Tristate.none;

    public static Tristate merge(this Tristate value, Tristate other) =>
        value == Tristate.isTrue || other == Tristate.isTrue ? Tristate.isTrue
        : value == Tristate.isFalse || other == Tristate.isFalse ? Tristate.isFalse
        : Tristate.none;
}

[Flags]
public enum SemanticsFlag : long
{
    none = 0,
    hasCheckedState = 1L << 0,
    isChecked = 1L << 1,
    isCheckStateMixed = 1L << 2,
    hasSelectedState = 1L << 3,
    isSelected = 1L << 4,
    isButton = 1L << 5,
    isTextField = 1L << 6,
    isFocused = 1L << 7,
    hasEnabledState = 1L << 8,
    isEnabled = 1L << 9,
    isInMutuallyExclusiveGroup = 1L << 10,
    isHeader = 1L << 11,
    isObscured = 1L << 12,
    scopesRoute = 1L << 13,
    namesRoute = 1L << 14,
    isHidden = 1L << 15,
    isImage = 1L << 16,
    isLiveRegion = 1L << 17,
    hasToggledState = 1L << 18,
    isToggled = 1L << 19,
    hasImplicitScrolling = 1L << 20,
    isMultiline = 1L << 21,
    isReadOnly = 1L << 22,
    isFocusable = 1L << 23,
    isLink = 1L << 24,
    isSlider = 1L << 25,
    isKeyboardKey = 1L << 26,
    hasExpandedState = 1L << 27,
    isExpanded = 1L << 28,
    hasRequiredState = 1L << 29,
    isRequired = 1L << 30,
}

public sealed record SemanticsFlags(
    CheckedState isChecked = CheckedState.none,
    Tristate isSelected = Tristate.none,
    Tristate isEnabled = Tristate.none,
    Tristate isToggled = Tristate.none,
    Tristate isExpanded = Tristate.none,
    Tristate isRequired = Tristate.none,
    Tristate isFocused = Tristate.none,
    bool isButton = false,
    bool isTextField = false,
    bool isInMutuallyExclusiveGroup = false,
    bool isHeader = false,
    bool isObscured = false,
    bool scopesRoute = false,
    bool namesRoute = false,
    bool isHidden = false,
    bool isImage = false,
    bool isLiveRegion = false,
    bool hasImplicitScrolling = false,
    bool isMultiline = false,
    bool isReadOnly = false,
    bool isLink = false,
    bool isSlider = false,
    bool isKeyboardKey = false,
    bool isAccessibilityFocusBlocked = false
)
{
    public static SemanticsFlags none { get; } = new();

    public SemanticsFlags copyWith(
        CheckedState? isChecked = null,
        Tristate? isSelected = null,
        Tristate? isEnabled = null,
        Tristate? isToggled = null,
        Tristate? isExpanded = null,
        Tristate? isRequired = null,
        Tristate? isFocused = null,
        bool? isButton = null,
        bool? isTextField = null,
        bool? isInMutuallyExclusiveGroup = null,
        bool? isHeader = null,
        bool? isObscured = null,
        bool? scopesRoute = null,
        bool? namesRoute = null,
        bool? isHidden = null,
        bool? isImage = null,
        bool? isLiveRegion = null,
        bool? hasImplicitScrolling = null,
        bool? isMultiline = null,
        bool? isReadOnly = null,
        bool? isLink = null,
        bool? isSlider = null,
        bool? isKeyboardKey = null,
        bool? isAccessibilityFocusBlocked = null
    ) =>
        new(
            isChecked ?? this.isChecked,
            isSelected ?? this.isSelected,
            isEnabled ?? this.isEnabled,
            isToggled ?? this.isToggled,
            isExpanded ?? this.isExpanded,
            isRequired ?? this.isRequired,
            isFocused ?? this.isFocused,
            isButton ?? this.isButton,
            isTextField ?? this.isTextField,
            isInMutuallyExclusiveGroup ?? this.isInMutuallyExclusiveGroup,
            isHeader ?? this.isHeader,
            isObscured ?? this.isObscured,
            scopesRoute ?? this.scopesRoute,
            namesRoute ?? this.namesRoute,
            isHidden ?? this.isHidden,
            isImage ?? this.isImage,
            isLiveRegion ?? this.isLiveRegion,
            hasImplicitScrolling ?? this.hasImplicitScrolling,
            isMultiline ?? this.isMultiline,
            isReadOnly ?? this.isReadOnly,
            isLink ?? this.isLink,
            isSlider ?? this.isSlider,
            isKeyboardKey ?? this.isKeyboardKey,
            isAccessibilityFocusBlocked ?? this.isAccessibilityFocusBlocked
        );

    public SemanticsFlags merge(SemanticsFlags other) =>
        new(
            MergeChecked(isChecked, other.isChecked),
            isSelected.merge(other.isSelected),
            isEnabled.merge(other.isEnabled),
            isToggled.merge(other.isToggled),
            isExpanded.merge(other.isExpanded),
            isRequired.merge(other.isRequired),
            isFocused.merge(other.isFocused),
            isButton || other.isButton,
            isTextField || other.isTextField,
            isInMutuallyExclusiveGroup || other.isInMutuallyExclusiveGroup,
            isHeader || other.isHeader,
            isObscured || other.isObscured,
            scopesRoute || other.scopesRoute,
            namesRoute || other.namesRoute,
            isHidden || other.isHidden,
            isImage || other.isImage,
            isLiveRegion || other.isLiveRegion,
            hasImplicitScrolling || other.hasImplicitScrolling,
            isMultiline || other.isMultiline,
            isReadOnly || other.isReadOnly,
            isLink || other.isLink,
            isSlider || other.isSlider,
            isKeyboardKey || other.isKeyboardKey,
            isAccessibilityFocusBlocked || other.isAccessibilityFocusBlocked
        );

    public bool hasConflictingFlags(SemanticsFlags other) =>
        Conflicts(isChecked, other.isChecked)
        || isSelected.hasConflict(other.isSelected)
        || isEnabled.hasConflict(other.isEnabled)
        || isToggled.hasConflict(other.isToggled)
        || isExpanded.hasConflict(other.isExpanded)
        || isRequired.hasConflict(other.isRequired)
        || isFocused.hasConflict(other.isFocused);

    public List<string> toStrings()
    {
        var result = new List<string>();
        if (isChecked != CheckedState.none)
        {
            result.Add(nameof(isChecked));
        }

        if (isSelected != Tristate.none)
        {
            result.Add(nameof(isSelected));
        }

        if (isEnabled != Tristate.none)
        {
            result.Add(nameof(isEnabled));
        }

        if (isToggled != Tristate.none)
        {
            result.Add(nameof(isToggled));
        }

        if (isExpanded != Tristate.none)
        {
            result.Add(nameof(isExpanded));
        }

        if (isRequired != Tristate.none)
        {
            result.Add(nameof(isRequired));
        }

        if (isFocused != Tristate.none)
        {
            result.Add(nameof(isFocused));
        }

        if (isButton)
        {
            result.Add(nameof(isButton));
        }

        if (isTextField)
        {
            result.Add(nameof(isTextField));
        }

        if (isInMutuallyExclusiveGroup)
        {
            result.Add(nameof(isInMutuallyExclusiveGroup));
        }

        if (isHeader)
        {
            result.Add(nameof(isHeader));
        }

        if (isObscured)
        {
            result.Add(nameof(isObscured));
        }

        if (scopesRoute)
        {
            result.Add(nameof(scopesRoute));
        }

        if (namesRoute)
        {
            result.Add(nameof(namesRoute));
        }

        if (isHidden)
        {
            result.Add(nameof(isHidden));
        }

        if (isImage)
        {
            result.Add(nameof(isImage));
        }

        if (isLiveRegion)
        {
            result.Add(nameof(isLiveRegion));
        }

        if (hasImplicitScrolling)
        {
            result.Add(nameof(hasImplicitScrolling));
        }

        if (isMultiline)
        {
            result.Add(nameof(isMultiline));
        }

        if (isReadOnly)
        {
            result.Add(nameof(isReadOnly));
        }

        if (isLink)
        {
            result.Add(nameof(isLink));
        }

        if (isSlider)
        {
            result.Add(nameof(isSlider));
        }

        if (isKeyboardKey)
        {
            result.Add(nameof(isKeyboardKey));
        }

        if (isAccessibilityFocusBlocked)
        {
            result.Add(nameof(isAccessibilityFocusBlocked));
        }

        return result;
    }

    private static bool Conflicts(CheckedState left, CheckedState right) =>
        left != CheckedState.none && right != CheckedState.none;

    private static CheckedState MergeChecked(CheckedState left, CheckedState right) =>
        left != CheckedState.none ? left : right;
}

public sealed record SemanticsNodeUpdate(
    int id,
    Rect rect,
    string? label,
    string? value,
    SemanticsAction actions,
    IReadOnlyList<int> children,
    SemanticsFlags? flags = null,
    SemanticsRole role = SemanticsRole.none,
    int? traversalParent = null,
    int? indexInParent = null,
    long textSelectionBase = -1,
    long textSelectionExtent = -1,
    double? scrollPosition = null,
    double? scrollExtentMax = null,
    double? scrollExtentMin = null,
    string? identifier = null,
    string? hint = null,
    string? tooltip = null,
    string? increasedValue = null,
    string? decreasedValue = null,
    long? headingLevel = null,
    string? linkUrl = null,
    SemanticsValidationResult validationResult = SemanticsValidationResult.none,
    SemanticsHitTestBehavior hitTestBehavior = SemanticsHitTestBehavior.defer,
    SemanticsInputType inputType = SemanticsInputType.none,
    string? minValue = null,
    string? maxValue = null,
    long? maxValueLength = null,
    long? currentValueLength = null,
    long? scrollChildCount = null,
    long? scrollIndex = null,
    IReadOnlyList<string>? controlsNodes = null,
    Locale? locale = null,
    IReadOnlyList<double>? coordinateTransform = null,
    long? platformViewId = null,
    SemanticsTextGeometry? textGeometry = null
)
{
    public TextDirection? textDirection { get; init; }
}

public enum SemanticsUpdateUrgency
{
    /// <summary>Let the host classify the node delta. Geometry-only scroll work may be coalesced.</summary>
    automatic,

    /// <summary>Do not defer this update; it changes an assistive-technology interaction boundary.</summary>
    immediate,

    /// <summary>Flush the latest scroll geometry when a scroll activity reaches rest.</summary>
    scrollEnd,
}

public sealed record SemanticsUpdate(
    long generation,
    IReadOnlyList<SemanticsNodeUpdate> nodes,
    SemanticsUpdateUrgency urgency = SemanticsUpdateUrgency.automatic,
    double viewDevicePixelRatio = 1
)
{
    /// <summary>Changes relative to the exact preceding projected snapshot, when its topology is retained.</summary>
    public SemanticsSnapshotChanges? snapshotChanges { get; init; }
}

public sealed record SemanticsSnapshotChanges(
    IReadOnlyList<SemanticsNodeUpdate> previousNodes,
    IReadOnlyList<SemanticsNodeUpdate> changedNodes
);

/// <summary>
/// Projects the framework's parent-relative semantics rectangles into logical view
/// coordinates. Native hosts keep a flat accessibility surface, while DOM hosts can
/// subtract the projected parent origin when reconstructing the semantic hierarchy.
/// </summary>
public static class SemanticsGeometryProjection
{
    // Selection changes retain glyph geometry. Keep only the latest projection
    // for an immutable source snapshot, without retaining that source's lifetime.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SemanticsTextGeometry, TextProjection> TextProjections = new();
    private sealed class TextProjection
    {
        internal readonly double[] Matrix = new double[16];
        internal Rect Clip = Rect.zero;
        internal SemanticsTextGeometry? Geometry;
    }

    internal static SemanticsTextGeometry ProjectText(SemanticsTextGeometry source, Matrix4 transform, Rect clip)
    {
        var cache = TextProjections.GetValue(source, static _ => new TextProjection());
        lock (cache)
        {
            var same = cache.Geometry is not null && cache.Clip == clip;
            for (var i = 0; same && i < 16; i++) same = cache.Matrix[i] == transform.storage[i];
            if (same) return cache.Geometry!;
            var geometry = TransformText(source, transform, clip);
            for (var i = 0; i < 16; i++) cache.Matrix[i] = transform.storage[i];
            cache.Clip = clip;
            return cache.Geometry = geometry;
        }
    }

    // Keep the capturing delegate off the cache-hit path.
    private static SemanticsTextGeometry TransformText(SemanticsTextGeometry source, Matrix4 transform, Rect clip) =>
        source.Transform(rect => TransformRect(rect, transform), clip);
    public static IReadOnlyList<SemanticsNodeUpdate> ToViewCoordinates(
        IEnumerable<SemanticsNodeUpdate> source,
        double viewDevicePixelRatio = 1
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!double.IsFinite(viewDevicePixelRatio) || viewDevicePixelRatio <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(viewDevicePixelRatio));
        }

        var input = source.ToArray();
        var nodes = input.ToDictionary(node => node.id);
        var childIds = nodes.Values.SelectMany(node => node.children).ToHashSet();
        var projected = new Dictionary<int, SemanticsNodeUpdate>();

        foreach (
            var root in nodes
                .Values.Where(node => !childIds.Contains(node.id))
                .OrderBy(node => node.id)
        )
        {
            Project(root.id, RootTransform(root), nodes, projected, []);
        }

        foreach (
            var orphan in nodes
                .Values.Where(node => !projected.ContainsKey(node.id))
                .OrderBy(node => node.id)
        )
        {
            Project(orphan.id, RootTransform(orphan), nodes, projected, []);
        }

        return input.Select(node => projected[node.id]).ToArray();

        Matrix4 RootTransform(SemanticsNodeUpdate root) =>
            root.coordinateTransform is { Count: 16 }
                ? Matrix4.diagonal3Values(1 / viewDevicePixelRatio, 1 / viewDevicePixelRatio, 1)
                : Matrix4.identity(); // Direct legacy host nodes already use logical view coordinates.
    }

    private static void Project(
        int id,
        Matrix4 parentTransform,
        IReadOnlyDictionary<int, SemanticsNodeUpdate> nodes,
        IDictionary<int, SemanticsNodeUpdate> projected,
        HashSet<int> activePath
    )
    {
        if (
            projected.ContainsKey(id)
            || !nodes.TryGetValue(id, out var node)
            || !activePath.Add(id)
        )
        {
            return;
        }

        var transform = new Matrix4(parentTransform.storage);
        var explicitTransform = node.coordinateTransform is { Count: 16 };
        if (explicitTransform)
        {
            transform.multiply(new Matrix4(node.coordinateTransform!));
        }

        var rect = TransformRect(node.rect, transform);
        projected[id] = node with { rect = rect, coordinateTransform = null,
            textGeometry = node.flags?.isObscured == true || node.textGeometry is null
                ? null : ProjectText(node.textGeometry, transform, rect) };
        // Legacy manually supplied nodes use a rect-relative child origin. Framework
        // nodes carry a coordinate transform: a clipped rect must never move that origin.
        if (!explicitTransform)
        {
            transform.multiply(Matrix4.translationValues(node.rect.left, node.rect.top, 0));
        }

        foreach (var childId in node.children)
        {
            Project(childId, transform, nodes, projected, activePath);
        }

        activePath.Remove(id);
    }

    internal static Rect TransformRect(Rect rect, Matrix4 matrix)
    {
        // Same homogeneous projection as Matrix4.perspectiveTransform, without
        // allocating four vectors and an array for each node/text rectangle.
        var m = matrix.storage;
        (double X, double Y) Point(double x, double y)
        {
            var tx = m[0] * x + m[4] * y + m[12];
            var ty = m[1] * x + m[5] * y + m[13];
            var w = m[3] * x + m[7] * y + m[15];
            return w == 0 || w == 1 ? (tx, ty) : (tx / w, ty / w);
        }
        var a = Point(rect.left, rect.top);
        var b = Point(rect.right, rect.top);
        var c = Point(rect.left, rect.bottom);
        var d = Point(rect.right, rect.bottom);
        return new Rect(
            Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)),
            Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)),
            Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)),
            Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y))
        );
    }
}

[Flags]
public enum SemanticsNodeProperty
{
    none = 0,
    bounds = 1 << 0,
    label = 1 << 1,
    value = 1 << 2,
    actions = 1 << 3,
    flags = 1 << 4,
    role = 1 << 5,
    children = 1 << 6,
    traversal = 1 << 7,
    selection = 1 << 8,

    /// <summary>
    /// The current logical scroll offset and its framework-provided extents.
    /// This remains distinct from node bounds: native accessibility providers
    /// use it to expose an accurate Scroll pattern without inventing a second
    /// scroll authority.
    /// </summary>
    scroll = 1 << 9,

    /// <summary>Accessible name supplements, role metadata, ranges, and relationships.</summary>
    metadata = 1 << 10,

    /// <summary>Text layout and its projected glyph rectangles.</summary>
    textGeometry = 1 << 11,
}

public sealed record SemanticsNodeDelta(
    int id,
    SemanticsNodeProperty changedProperties,
    int previousContentHash,
    int contentHash
)
{
    public bool IsGeometryOnly =>
        (changedProperties & ~(SemanticsNodeProperty.bounds | SemanticsNodeProperty.scroll | SemanticsNodeProperty.textGeometry))
        == SemanticsNodeProperty.none;
}

public sealed record SemanticsUpdateDelta(
    IReadOnlyList<SemanticsNodeDelta> changedNodes,
    IReadOnlyList<int> removedNodeIds
)
{
    public bool HasChanges => changedNodes.Count != 0 || removedNodeIds.Count != 0;
    public bool HasTopologyChange =>
        removedNodeIds.Count != 0
        || changedNodes.Any(delta =>
            delta.previousContentHash == 0
            || delta.changedProperties.HasFlag(SemanticsNodeProperty.children)
            || delta.changedProperties.HasFlag(SemanticsNodeProperty.traversal)
        );
    public bool IsGeometryOnly =>
        changedNodes.Count != 0
        && removedNodeIds.Count == 0
        && changedNodes.All(delta => delta.IsGeometryOnly);

    // A virtualized scroll routinely inserts and removes semantics nodes. Treating that
    // topology churn as urgent bypasses the host's accessibility-rate limiter and makes
    // native layout work compete with every visual frame. Existing interactive content
    // mutations remain urgent; topology is flushed by the next bounded apply or by an
    // explicit immediate/scrollEnd update.
    public bool RequiresImmediateFlush =>
        changedNodes.Any(delta =>
            delta.previousContentHash != 0
            && (
                delta.changedProperties
                & (
                    SemanticsNodeProperty.label
                    | SemanticsNodeProperty.value
                    | SemanticsNodeProperty.actions
                    | SemanticsNodeProperty.flags
                    | SemanticsNodeProperty.role
                    | SemanticsNodeProperty.selection
                    | SemanticsNodeProperty.metadata
                )
            ) != 0
        );
}

/// <summary>
/// Host-neutral semantics delta classifier. It keeps the framework's full node snapshots
/// cheap for hosts that need native accessibility overlays, while making the set of native
/// property writes and the 15-fps eligibility explicit.
/// </summary>
public static class SemanticsUpdateDiffer
{
    /// <summary>Checks a snapshot without allocating deltas or hashing unchanged content.</summary>
    public static bool HasChanges(
        IReadOnlyDictionary<int, SemanticsNodeUpdate> previous,
        IReadOnlyList<SemanticsNodeUpdate> current
    )
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        if (previous.Count != current.Count)
        {
            return true;
        }
        foreach (var node in current)
        {
            if (!previous.TryGetValue(node.id, out var oldNode)
                || ChangedProperties(oldNode, node) != SemanticsNodeProperty.none)
            {
                return true;
            }
        }
        return false;
    }

    public static SemanticsUpdateDelta Diff(
        IReadOnlyDictionary<int, SemanticsNodeUpdate> previous,
        IReadOnlyList<SemanticsNodeUpdate> current
    )
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        var changed = new List<SemanticsNodeDelta>();
        var currentIds = new HashSet<int>();
        foreach (var node in current)
        {
            currentIds.Add(node.id);
            if (!previous.TryGetValue(node.id, out var oldNode))
            {
                changed.Add(new(node.id, AllProperties, 0, ContentHash(node)));
                continue;
            }

            var properties = ChangedProperties(oldNode, node);
            if (properties != SemanticsNodeProperty.none)
            {
                changed.Add(new(node.id, properties, ContentHash(oldNode), ContentHash(node)));
            }
        }

        return new(
            changed,
            previous.Keys.Where(id => !currentIds.Contains(id)).OrderBy(id => id).ToArray()
        );
    }

    public static int ContentHash(SemanticsNodeUpdate node)
    {
        var hash = new HashCode();
        hash.Add(node.label, StringComparer.Ordinal);
        hash.Add(node.value, StringComparer.Ordinal);
        hash.Add(node.actions);
        hash.Add(node.flags);
        hash.Add(node.role);
        hash.Add(node.platformViewId);
        hash.Add(node.traversalParent);
        hash.Add(node.indexInParent);
        hash.Add(node.textSelectionBase);
        hash.Add(node.textSelectionExtent);
        hash.Add(node.scrollPosition);
        hash.Add(node.scrollExtentMax);
        hash.Add(node.scrollExtentMin);
        hash.Add(node.identifier, StringComparer.Ordinal);
        hash.Add(node.hint, StringComparer.Ordinal);
        hash.Add(node.tooltip, StringComparer.Ordinal);
        hash.Add(node.increasedValue, StringComparer.Ordinal);
        hash.Add(node.decreasedValue, StringComparer.Ordinal);
        hash.Add(node.headingLevel);
        hash.Add(node.linkUrl, StringComparer.Ordinal);
        hash.Add(node.validationResult);
        hash.Add(node.hitTestBehavior);
        hash.Add(node.inputType);
        hash.Add(node.minValue, StringComparer.Ordinal);
        hash.Add(node.maxValue, StringComparer.Ordinal);
        hash.Add(node.maxValueLength);
        hash.Add(node.currentValueLength);
        hash.Add(node.scrollChildCount);
        hash.Add(node.scrollIndex);
        if (node.controlsNodes is not null)
        {
            foreach (var controlledNode in node.controlsNodes)
            {
                hash.Add(controlledNode, StringComparer.Ordinal);
            }
        }

        hash.Add(node.locale);
        hash.Add(node.textDirection);
        if (node.textGeometry is { } geometry)
        {
            hash.Add(geometry.Text, StringComparer.Ordinal);
            hash.Add(geometry.Revision);
            foreach (var run in geometry.Runs) hash.Add(run);
        }
        foreach (var child in node.children)
        {
            hash.Add(child);
        }

        return hash.ToHashCode();
    }

    private const SemanticsNodeProperty AllProperties =
        SemanticsNodeProperty.bounds
        | SemanticsNodeProperty.label
        | SemanticsNodeProperty.value
        | SemanticsNodeProperty.actions
        | SemanticsNodeProperty.flags
        | SemanticsNodeProperty.role
        | SemanticsNodeProperty.children
        | SemanticsNodeProperty.traversal
        | SemanticsNodeProperty.selection
        | SemanticsNodeProperty.scroll
        | SemanticsNodeProperty.metadata
        | SemanticsNodeProperty.textGeometry;

    public static SemanticsNodeProperty ChangedProperties(
        SemanticsNodeUpdate previous,
        SemanticsNodeUpdate current
    )
    {
        var result = SemanticsNodeProperty.none;
        if (ReferenceEquals(previous, current)) return result;
        if (previous.textGeometry is { } oldGeometry ? !oldGeometry.ContentEquals(current.textGeometry) : current.textGeometry is not null)
            result |= SemanticsNodeProperty.textGeometry;
        if (
            previous.rect != current.rect
            || !(previous.coordinateTransform ?? []).SequenceEqual(
                current.coordinateTransform ?? []
            )
        )
        {
            result |= SemanticsNodeProperty.bounds;
        }

        if (!string.Equals(previous.label, current.label, StringComparison.Ordinal))
        {
            result |= SemanticsNodeProperty.label;
        }

        if (!string.Equals(previous.value, current.value, StringComparison.Ordinal))
        {
            result |= SemanticsNodeProperty.value;
        }

        if (previous.actions != current.actions)
        {
            result |= SemanticsNodeProperty.actions;
        }

        if (previous.flags != current.flags)
        {
            result |= SemanticsNodeProperty.flags;
        }

        if (previous.role != current.role)
        {
            result |= SemanticsNodeProperty.role;
        }

        if (previous.platformViewId != current.platformViewId)
        {
            result |= SemanticsNodeProperty.children;
        }

        if (!previous.children.SequenceEqual(current.children))
        {
            result |= SemanticsNodeProperty.children;
        }

        if (
            previous.traversalParent != current.traversalParent
            || previous.indexInParent != current.indexInParent
        )
        {
            result |= SemanticsNodeProperty.traversal;
        }

        if (
            previous.textSelectionBase != current.textSelectionBase
            || previous.textSelectionExtent != current.textSelectionExtent
        )
        {
            result |= SemanticsNodeProperty.selection;
        }

        if (
            previous.scrollPosition != current.scrollPosition
            || previous.scrollExtentMax != current.scrollExtentMax
            || previous.scrollExtentMin != current.scrollExtentMin
        )
        {
            result |= SemanticsNodeProperty.scroll;
        }
        if (
            !string.Equals(previous.identifier, current.identifier, StringComparison.Ordinal)
            || !string.Equals(previous.hint, current.hint, StringComparison.Ordinal)
            || !string.Equals(previous.tooltip, current.tooltip, StringComparison.Ordinal)
            || !string.Equals(
                previous.increasedValue,
                current.increasedValue,
                StringComparison.Ordinal
            )
            || !string.Equals(
                previous.decreasedValue,
                current.decreasedValue,
                StringComparison.Ordinal
            )
            || previous.headingLevel != current.headingLevel
            || !string.Equals(previous.linkUrl, current.linkUrl, StringComparison.Ordinal)
            || previous.validationResult != current.validationResult
            || previous.hitTestBehavior != current.hitTestBehavior
            || previous.inputType != current.inputType
            || !string.Equals(previous.minValue, current.minValue, StringComparison.Ordinal)
            || !string.Equals(previous.maxValue, current.maxValue, StringComparison.Ordinal)
            || previous.maxValueLength != current.maxValueLength
            || previous.currentValueLength != current.currentValueLength
            || previous.scrollChildCount != current.scrollChildCount
            || previous.scrollIndex != current.scrollIndex
            || !SequenceEqual(previous.controlsNodes, current.controlsNodes)
            || previous.locale != current.locale
            || previous.textDirection != current.textDirection
        )
        {
            result |= SemanticsNodeProperty.metadata;
        }
        return result;
    }

    private static bool SequenceEqual(IReadOnlyList<string>? left, IReadOnlyList<string>? right) =>
        ReferenceEquals(left, right)
        || (
            left is not null
            && right is not null
            && left.SequenceEqual(right, StringComparer.Ordinal)
        );
}

public sealed class SemanticsUpdateBuilder
{
    private readonly Dictionary<int, SemanticsNodeUpdate> _nodes = [];
    private long _generation;

    public void updateNode(SemanticsNodeUpdate node)
    {
        ArgumentNullException.ThrowIfNull(node);
        _nodes[node.id] = node;
    }

    public void UpdateTextGeometry(int id, SemanticsTextGeometry? geometry)
    {
        if (_nodes.TryGetValue(id, out var node))
        {
            var safe = node.flags?.isObscured == true ? null : geometry;
            if (ReferenceEquals(node.textGeometry, safe)
                && (safe is null || (node.actions & SemanticsAction.scrollToTextRange) != 0)) return;
            _nodes[id] = node with { textGeometry = safe,
                actions = safe is null ? node.actions : node.actions | SemanticsAction.scrollToTextRange };
        }
    }

    public void updateNode(
        long id,
        SemanticsFlags flags,
        long actions,
        Rect rect,
        string identifier,
        string label,
        object labelAttributes,
        string value,
        object valueAttributes,
        string increasedValue,
        object increasedValueAttributes,
        string decreasedValue,
        object decreasedValueAttributes,
        string hint,
        object hintAttributes,
        string tooltip,
        TextDirection? textDirection,
        long textSelectionBase,
        long textSelectionExtent,
        long platformViewId,
        long maxValueLength,
        long currentValueLength,
        long scrollChildren,
        long scrollIndex,
        double scrollPosition,
        double scrollExtentMax,
        double scrollExtentMin,
        object transform,
        long traversalParent,
        object hitTestTransform,
        object childrenInTraversalOrder,
        object childrenInHitTestOrder,
        object additionalActions,
        long headingLevel,
        string linkUrl,
        SemanticsRole role,
        List<string>? controlsNodes,
        SemanticsValidationResult validationResult,
        SemanticsHitTestBehavior hitTestBehavior,
        SemanticsInputType inputType,
        Locale? locale,
        string minValue,
        string maxValue
    )
    {
        var actionFlags = (SemanticsAction)actions;
        var traversalChildren = ToNodeIds(childrenInTraversalOrder);
        var hitTestChildren = ToNodeIds(childrenInHitTestOrder);
        updateNode(
            new SemanticsNodeUpdate(
                checked((int)id),
                rect,
                label,
                value,
                actionFlags,
                traversalChildren.Count > 0 ? traversalChildren : hitTestChildren,
                flags,
                role,
                traversalParent >= 0 ? checked((int)traversalParent) : null,
                null,
                textSelectionBase,
                textSelectionExtent,
                NormalizeOptionalDouble(scrollPosition),
                NormalizeOptionalDouble(scrollExtentMax),
                NormalizeOptionalDouble(scrollExtentMin),
                NullIfEmpty(identifier),
                NullIfEmpty(hint),
                NullIfEmpty(tooltip),
                NullIfEmpty(increasedValue),
                NullIfEmpty(decreasedValue),
                headingLevel > 0 ? headingLevel : null,
                NullIfEmpty(linkUrl),
                validationResult,
                hitTestBehavior,
                inputType,
                NullIfEmpty(minValue),
                NullIfEmpty(maxValue),
                NormalizeOptionalLong(maxValueLength),
                NormalizeOptionalLong(currentValueLength),
                NormalizeOptionalLong(scrollChildren),
                NormalizeOptionalLong(scrollIndex),
                controlsNodes?.ToArray(),
                locale,
                transform is IEnumerable<double> matrix && matrix.Count() == 16
                    ? matrix.ToArray()
                    : Matrix4.identity().storage.ToArray(),
                NormalizeOptionalLong(platformViewId)
            ) { textDirection = textDirection }
        );
    }

    // The generated framework ABI represents an absent scroll metric as NaN.
    // Host-neutral semantics use null instead, so consumers cannot mistake an
    // absent axis for a usable UIA Scroll range.
    private static double? NormalizeOptionalDouble(double value) =>
        double.IsFinite(value) ? value : null;

    private static long? NormalizeOptionalLong(long value) => value >= 0 ? value : null;

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    public void updateCustomAction(
        long id,
        string? label = null,
        string? hint = null,
        long overrideId = -1
    )
    {
        // Custom actions are transported alongside the next node batch by the
        // framework layer. The reduced host contract currently consumes only
        // node updates, so retaining the call is intentionally side-effect free.
    }

    public SemanticsUpdate build(long generation) =>
        new(generation, _nodes.Values.OrderBy(node => node.id).ToArray());

    public SemanticsUpdate build() => build(Interlocked.Increment(ref _generation));

    private static IReadOnlyList<int> ToNodeIds(object value) =>
        value switch
        {
            IEnumerable<int> integers => integers.ToArray(),
            IEnumerable<long> longs => longs
                .Select(checkedValue => checked((int)checkedValue))
                .ToArray(),
            System.Collections.IEnumerable items => items
                .Cast<object>()
                .Select(item =>
                    checked(
                        Convert.ToInt32(item, System.Globalization.CultureInfo.InvariantCulture)
                    )
                )
                .ToArray(),
            _ => [],
        };
}

public readonly record struct SemanticsActionEvent(
    ulong viewId,
    int nodeId,
    SemanticsAction action,
    object? arguments = null
)
{
    public SemanticsAction type => action;

    public SemanticsActionEvent copyWith(object? arguments = null) =>
        this with
        {
            arguments = arguments,
        };
}

public interface ISemanticsHostCapability
{
    // Conservative default: active/unknown consumers keep per-frame scroll values.
    bool CoalesceScrollOffsetsDuringActiveScroll => false;
    SemanticsFeatureSupport Features => new(Reason: "The active semantics provider does not expose detailed support.");
    event Action<SemanticsActionEvent>? Action;

    /// <summary>
    /// Whether this host benefits from coalescing geometry-only semantics work
    /// while viewport metrics are changing continuously. Native hosts remain
    /// immediate unless they opt in explicitly.
    /// </summary>
    bool CoalesceGeometryDuringActiveMetrics => false;

    void SetEnabled(bool enabled, DorotiUiInvocation invocation);

    void Update(SemanticsUpdate update, DorotiUiInvocation invocation);
}
