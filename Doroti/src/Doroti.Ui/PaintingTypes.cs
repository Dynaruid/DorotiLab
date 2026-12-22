using Doroti.Runtime;

namespace Doroti.Ui;

public enum BlendMode
{
    clear,
    src,
    dst,
    srcOver,
    dstOver,
    srcIn,
    dstIn,
    srcOut,
    dstOut,
    srcATop,
    dstATop,
    xor,
    plus,
    modulate,
    screen,
    overlay,
    darken,
    lighten,
    colorDodge,
    colorBurn,
    hardLight,
    softLight,
    difference,
    exclusion,
    multiply,
    hue,
    saturation,
    color,
    luminosity,
}

public enum BlurStyle
{
    normal,
    solid,
    outer,
    inner,
}

public enum BoxHeightStyle
{
    tight,
    max,
    includeLineSpacingMiddle,
    includeLineSpacingTop,
    includeLineSpacingBottom,
    strut,
}

public enum BoxWidthStyle
{
    tight,
    max,
}

public enum Clip
{
    none,
    hardEdge,
    antiAlias,
    antiAliasWithSaveLayer,
}

public enum FilterQuality
{
    none,
    low,
    medium,
    high,
}

public enum FontStyle
{
    normal,
    italic,
}

public enum PlaceholderAlignment
{
    baseline,
    aboveBaseline,
    belowBaseline,
    top,
    bottom,
    middle,
}

public enum TextBaseline
{
    alphabetic,
    ideographic,
}

public enum TextLeadingDistribution
{
    proportional,
    even,
}

public enum TileMode
{
    clamp,
    repeated,
    mirror,
    decal,
}

public enum PathFillType
{
    nonZero,
    evenOdd,
}

public enum PathOperation
{
    difference,
    intersect,
    union,
    xor,
    reverseDifference,
}

public enum TextDecorationStyle
{
    solid,
    doubleLine,
    dotted,
    dashed,
    wavy,
}

public readonly record struct Radius(double x, double y)
{
    public Radius(double radius)
        : this(radius, radius) { }

    public static Radius zero { get; } = new(0, 0);

    public static Radius circular(double radius) => new(radius, radius);

    public static Radius CreateCircular(double radius) => circular(radius);

    public static Radius elliptical(double x, double y) => new(x, y);

    public Radius clamp(Radius? minimum = null, Radius? maximum = null) =>
        new(
            Math.Clamp(
                x,
                minimum?.x ?? double.NegativeInfinity,
                maximum?.x ?? double.PositiveInfinity
            ),
            Math.Clamp(
                y,
                minimum?.y ?? double.NegativeInfinity,
                maximum?.y ?? double.PositiveInfinity
            )
        );

    public static Radius operator +(Radius left, Radius right) =>
        new(left.x + right.x, left.y + right.y);

    public static Radius operator -(Radius left, Radius right) =>
        new(left.x - right.x, left.y - right.y);

    public static Radius operator -(Radius value) => new(-value.x, -value.y);

    public static Radius operator *(Radius value, double operand) =>
        new(value.x * operand, value.y * operand);

    public static Radius operator /(Radius value, double operand) =>
        new(value.x / operand, value.y / operand);

    public static Radius operator %(Radius value, double operand) =>
        new(
            global::Doroti.Runtime.DartNumeric.Modulo(value.x, operand),
            global::Doroti.Runtime.DartNumeric.Modulo(value.y, operand)
        );

    public Radius ___(double operand) =>
        new(Math.Truncate(x / operand), Math.Truncate(y / operand));
}

public sealed record RRect(
    Rect outerRect,
    Radius tlRadius,
    Radius trRadius,
    Radius brRadius,
    Radius blRadius
)
{
    public RRect(Rect rect, Radius radius)
        : this(rect, radius, radius, radius, radius) { }

    public static RRect fromRectAndRadius(Rect rect, Radius radius) =>
        new(rect, radius, radius, radius, radius);

    public static RRect fromLTRBAndRadius(
        double left,
        double top,
        double right,
        double bottom,
        Radius radius
    ) => fromRectAndRadius(new(left, top, right, bottom), radius);

    public static RRect fromLTRBAndCorners(
        double left,
        double top,
        double right,
        double bottom,
        Radius? topLeft = null,
        Radius? topRight = null,
        Radius? bottomRight = null,
        Radius? bottomLeft = null
    ) =>
        fromRectAndCorners(
            new(left, top, right, bottom),
            topLeft,
            topRight,
            bottomRight,
            bottomLeft
        );

    public static RRect fromRectXY(Rect rect, double radiusX, double radiusY) =>
        fromRectAndRadius(rect, new(radiusX, radiusY));

    public static RRect fromLTRBXY(
        double left,
        double top,
        double right,
        double bottom,
        double radiusX,
        double radiusY
    ) => fromRectXY(new(left, top, right, bottom), radiusX, radiusY);

    public static RRect fromLTRBR(
        double left,
        double top,
        double right,
        double bottom,
        Radius radius
    ) => fromRectAndRadius(new(left, top, right, bottom), radius);

    public static RRect fromRectAndCorners(
        Rect rect,
        Radius? topLeft = null,
        Radius? topRight = null,
        Radius? bottomRight = null,
        Radius? bottomLeft = null
    ) =>
        new(
            rect,
            topLeft ?? Radius.zero,
            topRight ?? Radius.zero,
            bottomRight ?? Radius.zero,
            bottomLeft ?? Radius.zero
        );

    public Rect outerRectValue => outerRect;
    public double left => outerRect.left;
    public double top => outerRect.top;
    public double right => outerRect.right;
    public double bottom => outerRect.bottom;
    public double width => outerRect.width;
    public double height => outerRect.height;
    public Offset center => outerRect.center;
    public double shortestSide => outerRect.shortestSide;
    public double tlRadiusX => tlRadius.x;
    public double tlRadiusY => tlRadius.y;
    public double trRadiusX => trRadius.x;
    public double trRadiusY => trRadius.y;
    public double brRadiusX => brRadius.x;
    public double brRadiusY => brRadius.y;
    public double blRadiusX => blRadius.x;
    public double blRadiusY => blRadius.y;

    public RRect inflate(double delta) =>
        new(
            outerRect.inflate(delta),
            Inflate(tlRadius, delta),
            Inflate(trRadius, delta),
            Inflate(brRadius, delta),
            Inflate(blRadius, delta)
        );

    public RRect deflate(double delta) => inflate(-delta);

    public RRect shift(Offset offset) => this with { outerRect = outerRect.shift(offset) };

    public RRect scaleRadii()
    {
        // Scale every corner by the same factor until adjacent radii fit each side.
        var scale = 1.0;
        void Fit(double side, double sum)
        {
            if (sum > 0 && side < sum) scale = Math.Min(scale, Math.Max(0, side) / sum);
        }
        Fit(width, tlRadius.x + trRadius.x);
        Fit(width, blRadius.x + brRadius.x);
        Fit(height, tlRadius.y + blRadius.y);
        Fit(height, trRadius.y + brRadius.y);
        return scale == 1 ? this : new RRect(outerRect, tlRadius * scale, trRadius * scale, brRadius * scale, blRadius * scale);
    }

    public bool contains(Offset point)
    {
        if (!outerRect.contains(point))
        {
            return false;
        }

        // Radii that do not fit are drawn smaller.
        var scaled = scaleRadii();
        return CornerContains(point, left, top, scaled.tlRadius, 1, 1)
            && CornerContains(point, right, top, scaled.trRadius, -1, 1)
            && CornerContains(point, right, bottom, scaled.brRadius, -1, -1)
            && CornerContains(point, left, bottom, scaled.blRadius, 1, -1);
    }

    private static bool CornerContains(
        Offset point,
        double x,
        double y,
        Radius radius,
        double xDirection,
        double yDirection
    )
    {
        if (radius.x <= 0 || radius.y <= 0)
        {
            return true;
        }

        var centerX = x + (xDirection * radius.x);
        var centerY = y + (yDirection * radius.y);
        if ((point.dx - centerX) * xDirection >= 0 || (point.dy - centerY) * yDirection >= 0)
        {
            return true;
        }

        var normalizedX = (point.dx - centerX) / radius.x;
        var normalizedY = (point.dy - centerY) / radius.y;
        return (normalizedX * normalizedX) + (normalizedY * normalizedY) <= 1;
    }

    private static Radius Inflate(Radius radius, double delta) =>
        new(Math.Max(0, radius.x + delta), Math.Max(0, radius.y + delta));
}

public sealed record RSuperellipse(
    Rect outerRect,
    Radius tlRadius,
    Radius trRadius,
    Radius brRadius,
    Radius blRadius
)
{
    public RSuperellipse(Rect rect, Radius radius)
        : this(rect, radius, radius, radius, radius) { }

    public static RSuperellipse fromRectAndCorners(
        Rect rect,
        Radius? topLeft = null,
        Radius? topRight = null,
        Radius? bottomRight = null,
        Radius? bottomLeft = null
    ) =>
        new(
            rect,
            topLeft ?? Radius.zero,
            topRight ?? Radius.zero,
            bottomRight ?? Radius.zero,
            bottomLeft ?? Radius.zero
        );

    public static RSuperellipse fromRectAndRadius(Rect rect, Radius radius) =>
        new(rect, radius, radius, radius, radius);

    public RSuperellipse inflate(double delta) =>
        new(
            outerRect.inflate(delta),
            Inflate(tlRadius, delta),
            Inflate(trRadius, delta),
            Inflate(brRadius, delta),
            Inflate(blRadius, delta)
        );

    public RSuperellipse deflate(double delta) => inflate(-delta);

    public RSuperellipse shift(Offset offset) => this with { outerRect = outerRect.shift(offset) };

    public bool contains(Offset point)
    {
        if (!outerRect.contains(point))
        {
            return false;
        }

        var path = new Path();
        path.addRSuperellipse(this);
        return path.contains(point);
    }

    public double tlRadiusX => tlRadius.x;
    public double tlRadiusY => tlRadius.y;
    public double trRadiusX => trRadius.x;
    public double trRadiusY => trRadius.y;
    public double brRadiusX => brRadius.x;
    public double brRadiusY => brRadius.y;
    public double blRadiusX => blRadius.x;
    public double blRadiusY => blRadius.y;

    private static Radius Inflate(Radius radius, double delta) =>
        new(Math.Max(0, radius.x + delta), Math.Max(0, radius.y + delta));
}

public abstract class Shader;

public sealed class Gradient : Shader
{
    private enum GradientKind
    {
        Linear,
        Radial,
        Sweep,
    }

    private Gradient(
        GradientKind kind,
        Offset? begin = null,
        Offset? end = null,
        Offset? center = null,
        double radius = 0,
        Offset? focal = null,
        double focalRadius = 0,
        double startAngle = 0,
        double endAngle = Math.PI * 2,
        TileMode tileMode = TileMode.clamp,
        IReadOnlyList<Color>? colors = null,
        IReadOnlyList<double>? colorStops = null,
        IReadOnlyList<double>? matrix4 = null
    )
    {
        this.kind = kind;
        this.begin = begin;
        this.end = end;
        this.center = center;
        this.radius = radius;
        this.focal = focal;
        this.focalRadius = focalRadius;
        this.startAngle = startAngle;
        this.endAngle = endAngle;
        this.tileMode = tileMode;
        this.colors = Array.AsReadOnly(
            (colors ?? throw new ArgumentNullException(nameof(colors))).ToArray()
        );
        if (this.colors.Count < 2)
        {
            throw new ArgumentException("A gradient requires at least two colors.", nameof(colors));
        }

        var stops =
            colorStops?.ToArray()
            ?? Enumerable
                .Range(0, this.colors.Count)
                .Select(index => index / (double)(this.colors.Count - 1))
                .ToArray();
        if (
            stops.Length != this.colors.Count
            || stops.Any(value => !double.IsFinite(value))
            || stops.Zip(stops.Skip(1)).Any(pair => pair.First > pair.Second)
        )
        {
            throw new ArgumentException(
                "Gradient stops must be finite, ordered, and match the color count.",
                nameof(colorStops)
            );
        }

        this.colorStops = Array.AsReadOnly(stops);
        if (
            matrix4 is not null
            && (matrix4.Count != 16 || matrix4.Any(value => !double.IsFinite(value)))
        )
        {
            throw new ArgumentException(
                "A gradient matrix must contain 16 finite values.",
                nameof(matrix4)
            );
        }

        this.matrix4 = matrix4 is null ? null : Array.AsReadOnly(matrix4.ToArray());
    }

    public Gradient(
        Offset from,
        Offset to,
        IReadOnlyList<Color> colors,
        IReadOnlyList<double>? colorStops = null,
        TileMode tileMode = TileMode.clamp,
        IReadOnlyList<double>? matrix4 = null
    )
        : this(
            GradientKind.Linear,
            begin: from,
            end: to,
            tileMode: tileMode,
            colors: colors,
            colorStops: colorStops,
            matrix4: matrix4
        ) { }

    public Gradient(
        Offset center,
        double radius,
        IReadOnlyList<Color> colors,
        IReadOnlyList<double>? colorStops = null,
        TileMode tileMode = TileMode.clamp,
        IReadOnlyList<double>? matrix4 = null,
        Offset? focal = null,
        double focalRadius = 0
    )
        : this(
            GradientKind.Radial,
            center: center,
            radius: radius,
            focal: focal,
            focalRadius: focalRadius,
            tileMode: tileMode,
            colors: colors,
            colorStops: colorStops,
            matrix4: matrix4
        ) { }

    public Gradient(
        Offset center,
        IReadOnlyList<Color> colors,
        IReadOnlyList<double>? colorStops = null,
        TileMode tileMode = TileMode.clamp,
        double startAngle = 0,
        double endAngle = Math.PI * 2,
        IReadOnlyList<double>? matrix4 = null
    )
        : this(
            GradientKind.Sweep,
            center: center,
            startAngle: startAngle,
            endAngle: endAngle,
            tileMode: tileMode,
            colors: colors,
            colorStops: colorStops,
            matrix4: matrix4
        ) { }

    private GradientKind kind { get; }
    public Offset? begin { get; }
    public Offset? end { get; }
    public Offset? center { get; }
    public double radius { get; }
    public Offset? focal { get; }
    public double focalRadius { get; }
    public double startAngle { get; }
    public double endAngle { get; }
    public TileMode tileMode { get; }
    public IReadOnlyList<Color> colors { get; }
    public IReadOnlyList<double> colorStops { get; }
    public IReadOnlyList<double>? matrix4 { get; }

    public static Gradient linear(
        Offset from,
        Offset to,
        IReadOnlyList<Color> colors,
        IReadOnlyList<double>? colorStops = null,
        TileMode tileMode = TileMode.clamp,
        IReadOnlyList<double>? matrix4 = null
    ) => new(from, to, colors, colorStops, tileMode, matrix4);

    public static Gradient radial(
        Offset center,
        double radius,
        IReadOnlyList<Color> colors,
        IReadOnlyList<double>? colorStops = null,
        TileMode tileMode = TileMode.clamp,
        IReadOnlyList<double>? matrix4 = null,
        Offset? focal = null,
        double focalRadius = 0
    ) => new(center, radius, colors, colorStops, tileMode, matrix4, focal, focalRadius);

    public static Gradient sweep(
        Offset center,
        IReadOnlyList<Color> colors,
        IReadOnlyList<double>? colorStops = null,
        TileMode tileMode = TileMode.clamp,
        double startAngle = 0,
        double endAngle = Math.PI * 2,
        IReadOnlyList<double>? matrix4 = null
    ) => new(center, colors, colorStops, tileMode, startAngle, endAngle, matrix4);
}

public sealed class ImageShader(
    Image image,
    TileMode tmx,
    TileMode tmy,
    Matrix4 matrix4,
    FilterQuality? filterQuality = null
) : Shader
{
    public Image image { get; } = image;
    public TileMode tmx { get; } = tmx;
    public TileMode tmy { get; } = tmy;
    public Matrix4 matrix4 { get; } = matrix4;
    public FilterQuality? filterQuality { get; } = filterQuality;
}

public enum ColorFilterKind
{
    mode,
    matrix,
    linearToSrgbGamma,
    srgbToLinearGamma,
}

public sealed record ColorFilter
{
    private ColorFilter(
        ColorFilterKind kind,
        Color? color = null,
        BlendMode blendMode = BlendMode.srcOver,
        IReadOnlyList<double>? values = null
    )
    {
        this.kind = kind;
        this.color = color;
        this.blendMode = blendMode;
        if (
            kind == ColorFilterKind.matrix
            && (values is not { Count: 20 } || values.Any(value => !double.IsFinite(value)))
        )
        {
            throw new ArgumentException(
                "A color matrix must contain 20 finite values.",
                nameof(values)
            );
        }

        matrixValues = values is null ? null : Array.AsReadOnly(values.ToArray());
    }

    public ColorFilterKind kind { get; }
    public Color? color { get; }
    public BlendMode blendMode { get; }
    public IReadOnlyList<double>? matrixValues { get; }

    public static ColorFilter mode(Color color, BlendMode blendMode) =>
        new(
            ColorFilterKind.mode,
            color ?? throw new ArgumentNullException(nameof(color)),
            blendMode
        );

    public static ColorFilter matrix(IReadOnlyList<double> matrix) =>
        new(ColorFilterKind.matrix, values: matrix);

    public static ColorFilter linearToSrgbGamma() => new(ColorFilterKind.linearToSrgbGamma);

    public static ColorFilter srgbToLinearGamma() => new(ColorFilterKind.srgbToLinearGamma);

    public static ColorFilter saturation(double saturation)
    {
        if (!double.IsFinite(saturation))
            throw new ArgumentOutOfRangeException(nameof(saturation));
        var r = (1 - saturation) * .2126;
        var g = (1 - saturation) * .7152;
        var b = (1 - saturation) * .0722;
        return matrix([
            r + saturation,
            g,
            b,
            0,
            0,
            r,
            g + saturation,
            b,
            0,
            0,
            r,
            g,
            b + saturation,
            0,
            0,
            0,
            0,
            0,
            1,
            0,
        ]);
    }
}

public enum ImageFilterMorphology
{
    dilate,
    erode,
}

public sealed partial record ImageFilter
{
    // Doroti's production renderers implement shader filters on both Ganesh and
    // Graphite. This advertises that API capability, not a CPU canvas fallback.
    public static bool isShaderFilterSupported => true;

    public ImageFilter(
        double sigmaX = 0,
        double sigmaY = 0,
        TileMode tileMode = TileMode.clamp,
        Rect? bounds = null
    )
    {
        this.sigmaX = sigmaX;
        this.sigmaY = sigmaY;
        this.tileMode = tileMode;
        this.bounds = bounds;
    }

    public ImageFilter(ImageFilter outer, ImageFilter inner)
    {
        this.outer = outer;
        this.inner = inner;
    }

    public ImageFilter(ColorFilter outer, ImageFilter inner)
    {
        colorFilter = outer;
        this.inner = inner;
    }

    public ImageFilter(ColorFilter filter)
    {
        colorFilter = filter;
    }

    public static implicit operator ImageFilter(ColorFilter filter) => new(filter);

    public static ImageFilter dilate(double radiusX = 0, double radiusY = 0) =>
        new(ImageFilterMorphology.dilate, radiusX, radiusY);

    public static ImageFilter erode(double radiusX = 0, double radiusY = 0) =>
        new(ImageFilterMorphology.erode, radiusX, radiusY);

    private ImageFilter(ImageFilterMorphology morphology, double radiusX, double radiusY)
    {
        if (!double.IsFinite(radiusX) || radiusX < 0 || radiusX > float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(radiusX));
        if (!double.IsFinite(radiusY) || radiusY < 0 || radiusY > float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(radiusY));
        this.morphology = morphology;
        this.radiusX = radiusX;
        this.radiusY = radiusY;
    }

    public ImageFilter(
        IReadOnlyList<double> matrix4,
        FilterQuality filterQuality = FilterQuality.low
    )
    {
        this.matrix4 = matrix4;
        this.filterQuality = filterQuality;
    }

    public ImageFilter(FragmentShader shader, FilterQuality filterQuality = FilterQuality.none)
    {
        this.shader = shader ?? throw new ArgumentNullException(nameof(shader));
        shaderRevision = shader.revision;
        var source = shader.program.source;
        var firstFloatUniform = System.Text.RegularExpressions.Regex.Match(
            source,
            @"(?m)^\s*(?:layout\s*\([^)]*\)\s*)?uniform\s+(?<type>(?:float|half)(?:[234](?:x[234])?)?)\s+[A-Za-z_]\w*\s*(?:\[\s*\d+\s*\])?\s*;"
        );
        if (
            !firstFloatUniform.Success
            || firstFloatUniform.Groups["type"].Value is not ("float2" or "half2")
        )
        {
            throw new InvalidOperationException(
                "ImageFilter.shader requires the first float uniform to be a float2 input size."
            );
        }

        if (
            !System.Text.RegularExpressions.Regex.IsMatch(
                source,
                @"(?m)^\s*(?:layout\s*\([^)]*\)\s*)?uniform\s+shader\s+[A-Za-z_]\w*\s*;"
            )
        )
        {
            throw new InvalidOperationException(
                "ImageFilter.shader requires at least one shader sampler for the filtered child."
            );
        }

        this.filterQuality = filterQuality;
    }

    /// <summary>Optional native effect intent; ordinary image filters retain exact Gaussian semantics.</summary>
    public PlatformEffectStyle? PlatformEffectIntent { get; init; }
    public double sigmaX { get; }
    public double sigmaY { get; }
    public ImageFilterMorphology? morphology { get; }
    public double radiusX { get; }
    public double radiusY { get; }
    public TileMode tileMode { get; }
    public Rect? bounds { get; }
    public ImageFilter? outer { get; }
    public ImageFilter? inner { get; }
    public ColorFilter? colorFilter { get; }
    public FragmentShader? shader { get; }
    internal long shaderRevision { get; }
    public IReadOnlyList<double>? matrix4 { get; }
    public FilterQuality filterQuality { get; }
    public string debugShortDescription =>
        outer is not null && inner is not null
            ? $"{inner.debugShortDescription} -> {outer.debugShortDescription}"
        : VariableBlur is not null ? "variableBlur"
        : shader is not null ? "shader"
        : matrix4 is not null ? "matrix"
        : morphology is { } operation ? operation.ToString()
        : colorFilter is not null ? "color"
        : "blur";
}

public sealed record MaskFilter
{
    private MaskFilter(BlurStyle style, double sigma)
    {
        if (!double.IsFinite(sigma) || sigma < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sigma));
        }

        this.style = style;
        this.sigma = sigma;
    }

    public BlurStyle style { get; }
    public double sigma { get; }

    public static MaskFilter blur(BlurStyle style, double sigma) => new(style, sigma);
}

public class Shadow(Color color, Offset offset, double blurRadius)
{
    public Shadow(double blurRadius = 0)
        : this(new Color(0xFF000000L), Offset.zero, blurRadius) { }

    public Color color { get; } = color;
    public Offset offset { get; } = offset;
    public double blurRadius { get; } = blurRadius;
    public double blurSigma => convertRadiusToSigma(blurRadius);

    /// <summary>The sigma for <see cref="MaskFilter.blur"/>. No radius means no blur.</summary>
    public static double convertRadiusToSigma(double radius) =>
        radius > 0 ? (radius * 0.57735) + 0.5 : 0;

    public virtual Paint toPaint() =>
        new() { color = color, maskFilter = MaskFilter.blur(BlurStyle.normal, blurSigma) };

    /// <summary>This shadow with its offset and blur radius multiplied.</summary>
    public virtual Shadow scale(double factor) =>
        new(color, offset * factor, blurRadius * factor);

    public override bool Equals(object? other) =>
        ReferenceEquals(this, other)
        || (
            other is Shadow shadow
            && shadow.color.Equals(color)
            && shadow.offset.Equals(offset)
            && shadow.blurRadius == blurRadius
        );

    public override int GetHashCode() => HashCode.Combine(color, offset, blurRadius);
}

public sealed class Picture : IDisposable
{
    private static long _nextSnapshotIdentity;
    internal long SnapshotIdentity { get; } = Interlocked.Increment(ref _nextSnapshotIdentity);
    private int _disposed;

    public Picture(IReadOnlyList<CanvasCommand>? commands = null)
        : this((commands ?? []).ToArray()) { }

    private Picture(CanvasCommand[] ownedCommands) => Commands = Array.AsReadOnly(ownedCommands);

    // The array is the caller's to give away. The commands in it never change.
    internal static Picture FromOwnedCommands(CanvasCommand[] ownedCommands) =>
        new(ownedCommands ?? throw new ArgumentNullException(nameof(ownedCommands)));

    public IReadOnlyList<CanvasCommand> Commands { get; }
    public bool debugDisposed => Volatile.Read(ref _disposed) != 0;

    public void Dispose() => Interlocked.Exchange(ref _disposed, 1);

    public void dispose() => Dispose();

    public Future<Image> toImage(long width, long height)
    {
        ObjectDisposedException.ThrowIf(debugDisposed, this);
        if (
            width <= 0
            || height <= 0
            || width > int.MaxValue
            || height > int.MaxValue
            || width * height > int.MaxValue / 4
        )
        {
            throw new ArgumentOutOfRangeException(
                nameof(width),
                "Image dimensions must be positive and fit an RGBA byte buffer."
            );
        }

        var invocation = DorotiUiInvocation.Managed("Doroti.Ui#Picture.toImage");
        var dispatcher = PlatformDispatcher.instance;
        var view =
            dispatcher.implicitView
            ?? dispatcher.views.FirstOrDefault()
            ?? throw new DorotiCapabilityException(
                DorotiCapabilityIds.GraphicsImage,
                null,
                invocation,
                "picture rasterization requires an attached view"
            );
        return Future<Image>.fromTask(
            view.RequireCapability<IImageHostCapability>(
                    DorotiCapabilityIds.GraphicsImage,
                    invocation
                )
                .RasterizeAsync(this, (int)width, (int)height, invocation)
                .AsTask()
        );
    }
}

public sealed class PictureRecorder
{
    private readonly List<CanvasCommand> _commands = [];
    public bool isRecording { get; private set; } = true;
    internal List<CanvasCommand> commands => _commands;

    public Picture endRecording()
    {
        isRecording = false;
        return Picture.FromOwnedCommands(_commands.ToArray());
    }
}

public sealed record TargetImageSize(long? width, long? height);

public delegate TargetImageSize TargetImageSizeCallback(long intrinsicWidth, long intrinsicHeight);

public sealed record FrameInfo(Image image, Duration duration);

public sealed class Codec : IDisposable
{
    private readonly IReadOnlyList<FrameInfo> _frames;
    private int _next;

    public Codec(IReadOnlyList<FrameInfo> frames, long repetitionCount = 0)
    {
        _frames = frames;
        this.repetitionCount = repetitionCount;
    }

    public long frameCount => _frames.Count;
    public long repetitionCount { get; }

    public Future<FrameInfo> getNextFrame()
    {
        if (_frames.Count == 0)
        {
            return Future<FrameInfo>.error(new InvalidOperationException("codec has no frames"));
        }

        var frame = _frames[_next++ % _frames.Count];
        return Future<FrameInfo>.value(frame);
    }

    public void Dispose() { }

    public void dispose() => Dispose();
}

public sealed record TextBox(
    double left,
    double top,
    double right,
    double bottom,
    TextDirection direction
)
{
    public Rect toRect() => new(left, top, right, bottom);

    public double start => direction == TextDirection.ltr ? left : right;
    public double end => direction == TextDirection.ltr ? right : left;
}

public sealed record TextHeightBehavior(
    bool applyHeightToFirstAscent = true,
    bool applyHeightToLastDescent = true,
    TextLeadingDistribution? leadingDistribution = TextLeadingDistribution.proportional
);

public sealed record FontFeature(string feature, long value = 1)
{
    public static FontFeature enable(string feature) => new(feature);

    public static FontFeature disable(string feature) => new(feature, 0);
}

public sealed record FontVariation(string axis, double value);

public sealed record TextDecoration(long mask)
{
    public static TextDecoration none { get; } = new(0);
    public static TextDecoration underline { get; } = new(1);
    public static TextDecoration overline { get; } = new(2);
    public static TextDecoration lineThrough { get; } = new(4);

    public static TextDecoration combine(IReadOnlyList<TextDecoration> decorations) =>
        new(decorations.Aggregate(0L, (mask, item) => mask | item.mask));

    public bool contains(TextDecoration other) => (mask & other.mask) == other.mask;
}

// What a style paints besides glyphs in one color.
[Flags]
internal enum TextPaintParts
{
    none = 0,
    background = 1,
    shadows = 2,
    decoration = 4,

    // The glyphs need the whole foreground paint: a gradient, an outline, a blur, a blend mode.
    foreground = 8,
}

public sealed class TextStyle
{
    public TextStyle(
        Color? color = null,
        TextDecoration? decoration = null,
        Color? decorationColor = null,
        TextDecorationStyle? decorationStyle = null,
        double? decorationThickness = null,
        FontWeight? fontWeight = null,
        FontStyle? fontStyle = null,
        TextBaseline? textBaseline = null,
        string? fontFamily = null,
        IReadOnlyList<string>? fontFamilyFallback = null,
        double? fontSize = null,
        double? letterSpacing = null,
        double? wordSpacing = null,
        double? height = null,
        TextLeadingDistribution? leadingDistribution = null,
        Locale? locale = null,
        Paint? foreground = null,
        Paint? background = null,
        IReadOnlyList<Shadow>? shadows = null,
        IReadOnlyList<FontFeature>? fontFeatures = null,
        IReadOnlyList<FontVariation>? fontVariations = null
    )
    {
        this.color = color;
        this.decoration = decoration;
        this.decorationColor = decorationColor;
        this.decorationStyle = decorationStyle;
        this.decorationThickness = decorationThickness;
        this.fontWeight = fontWeight;
        this.fontStyle = fontStyle;
        this.textBaseline = textBaseline;
        this.foreground = foreground;
        this.fontFamily = fontFamily;
        this.fontFamilyFallback = fontFamilyFallback is null ? null : fontFamilyFallback.ToArray();
        this.fontSize = fontSize;
        this.letterSpacing = letterSpacing;
        this.wordSpacing = wordSpacing;
        this.height = height;
        this.leadingDistribution = leadingDistribution;
        this.locale = locale;
        this.background = background;
        this.shadows = shadows is null ? null : shadows.ToArray();
        this.fontFeatures = fontFeatures is null ? null : fontFeatures.ToArray();
        this.fontVariations = fontVariations is null ? null : fontVariations.ToArray();
    }

    public Color? color { get; }
    public TextDecoration? decoration { get; }
    public Color? decorationColor { get; }
    public TextDecorationStyle? decorationStyle { get; }
    public double? decorationThickness { get; }
    public FontWeight? fontWeight { get; }
    public FontStyle? fontStyle { get; }
    public TextBaseline? textBaseline { get; }
    public Paint? foreground { get; }
    public string? fontFamily { get; }
    public IReadOnlyList<string>? fontFamilyFallback { get; }
    public double? fontSize { get; }
    public double? letterSpacing { get; }
    public double? wordSpacing { get; }
    public double? height { get; }
    public TextLeadingDistribution? leadingDistribution { get; }
    public Locale? locale { get; }
    public Paint? background { get; }
    public IReadOnlyList<Shadow>? shadows { get; }
    public IReadOnlyList<FontFeature>? fontFeatures { get; }
    public IReadOnlyList<FontVariation>? fontVariations { get; }

    internal TextPaintParts PaintParts =>
        (background is null ? TextPaintParts.none : TextPaintParts.background)
        | (shadows is { Count: > 0 } ? TextPaintParts.shadows : TextPaintParts.none)
        | (decoration is { mask: not 0 } ? TextPaintParts.decoration : TextPaintParts.none)
        | (foreground is null or { IsSolidFill: true } ? TextPaintParts.none : TextPaintParts.foreground);

    internal TextStyle SnapshotForPainting() =>
        new(
            color,
            decoration,
            decorationColor,
            decorationStyle,
            decorationThickness,
            fontWeight,
            fontStyle,
            textBaseline,
            fontFamily,
            fontFamilyFallback,
            fontSize,
            letterSpacing,
            wordSpacing,
            height,
            leadingDistribution,
            locale,
            foreground?.SnapshotForText(),
            background?.SnapshotForText(),
            shadows,
            fontFeatures,
            fontVariations
        );

    internal TextStyle Merge(TextStyle overlay) =>
        new(
            color: overlay.foreground is null
                ? overlay.color ?? (foreground is null ? color : null)
                : null,
            decoration: overlay.decoration ?? decoration,
            decorationColor: overlay.decorationColor ?? decorationColor,
            decorationStyle: overlay.decorationStyle ?? decorationStyle,
            decorationThickness: overlay.decorationThickness ?? decorationThickness,
            fontWeight: overlay.fontWeight ?? fontWeight,
            fontStyle: overlay.fontStyle ?? fontStyle,
            textBaseline: overlay.textBaseline ?? textBaseline,
            fontFamily: overlay.fontFamily ?? fontFamily,
            fontFamilyFallback: overlay.fontFamilyFallback ?? fontFamilyFallback,
            fontSize: overlay.fontSize ?? fontSize,
            letterSpacing: overlay.letterSpacing ?? letterSpacing,
            wordSpacing: overlay.wordSpacing ?? wordSpacing,
            height: overlay.height ?? height,
            leadingDistribution: overlay.leadingDistribution ?? leadingDistribution,
            locale: overlay.locale ?? locale,
            foreground: overlay.foreground ?? (overlay.color is null ? foreground : null),
            background: overlay.background ?? background,
            shadows: overlay.shadows ?? shadows,
            fontFeatures: overlay.fontFeatures ?? fontFeatures,
            fontVariations: overlay.fontVariations ?? fontVariations
        );
}

public sealed record ParagraphTextRun(string Text, TextStyle Style)
{
    // Set on the U+FFFC run of a placeholder, which takes this space instead of a glyph.
    internal ParagraphPlaceholder? Placeholder { get; init; }
}

internal sealed record ParagraphPlaceholder(
    double Width,
    double Height,
    PlaceholderAlignment Alignment,
    double BaselineOffset,
    TextBaseline Baseline
)
{
    // The extent above and below the line's baseline. Either can be negative, for a
    // placeholder that lies completely on the other side.
    internal double Ascent { get; private init; }
    internal double Descent { get; private init; }

    /// <summary>Aligns the placeholder with the font of the text around it.</summary>
    internal ParagraphPlaceholder Measure(double fontAscent, double fontDescent)
    {
        var ideographic = Baseline == TextBaseline.ideographic ? fontDescent / 2 : 0;
        var ascent = Alignment switch
        {
            PlaceholderAlignment.baseline => BaselineOffset - ideographic,
            PlaceholderAlignment.aboveBaseline => Height - ideographic,
            PlaceholderAlignment.belowBaseline => -ideographic,
            PlaceholderAlignment.top => fontAscent,
            PlaceholderAlignment.bottom => Height - fontDescent,
            _ => (Height + fontAscent - fontDescent) / 2,
        };
        return this with { Ascent = ascent, Descent = Height - ascent };
    }
}

public sealed class ParagraphStyle
{
    public ParagraphStyle(
        TextAlign? textAlign = null,
        TextDirection? textDirection = null,
        long? maxLines = null,
        string? fontFamily = null,
        double? fontSize = null,
        double? height = null,
        FontWeight? fontWeight = null,
        FontStyle? fontStyle = null,
        StrutStyle? strutStyle = null,
        string? ellipsis = null,
        Locale? locale = null,
        TextHeightBehavior? textHeightBehavior = null
    )
    {
        this.textAlign = textAlign;
        this.textDirection = textDirection;
        this.fontFamily = fontFamily;
        this.fontSize = fontSize;
        this.height = height;
        this.fontWeight = fontWeight;
        this.fontStyle = fontStyle;
        this.maxLines = maxLines;
        this.ellipsis = ellipsis;
        this.locale = locale;
        this.textHeightBehavior = textHeightBehavior;
    }

    public TextAlign? textAlign { get; }
    public TextDirection? textDirection { get; }
    public string? fontFamily { get; }
    public double? fontSize { get; }
    public double? height { get; }
    public FontWeight? fontWeight { get; }
    public FontStyle? fontStyle { get; }
    public long? maxLines { get; }
    public string? ellipsis { get; }
    public Locale? locale { get; }
    public TextHeightBehavior? textHeightBehavior { get; }
}

public sealed class StrutStyle
{
    public StrutStyle(
        string? fontFamily = null,
        IReadOnlyList<string>? fontFamilyFallback = null,
        double? fontSize = null,
        double? height = null,
        TextLeadingDistribution? leadingDistribution = null,
        double? leading = null,
        FontWeight? fontWeight = null,
        FontStyle? fontStyle = null,
        bool? forceStrutHeight = false
    ) { }
}

public readonly record struct ParagraphConstraints(double width);

public sealed class ParagraphBuilder
{
    private readonly ParagraphStyle _style;
    private readonly List<string> _text = [];
    private readonly Stack<TextStyle> _styles = new();
    private readonly List<ParagraphTextRun> _runs = [];
    private readonly TextStyle _paragraphTextStyle;

    public ParagraphBuilder(ParagraphStyle style)
    {
        _style = style ?? throw new ArgumentNullException(nameof(style));
        _paragraphTextStyle = new TextStyle(
            color: new Color(0xFF000000),
            fontWeight: style.fontWeight ?? FontWeight.normal,
            fontStyle: style.fontStyle ?? FontStyle.normal,
            fontFamily: style.fontFamily,
            fontSize: style.fontSize ?? 14,
            height: style.height,
            locale: style.locale
        );
    }

    public long placeholderCount { get; private set; }

    public void pushStyle(TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        _styles.Push((_styles.Count == 0 ? _paragraphTextStyle : _styles.Peek()).Merge(style));
    }

    public void pop()
    {
        if (_styles.Count > 0)
        {
            _styles.Pop();
        }
    }

    public void addText(string text) => AddRun(text, null);

    private void AddRun(string text, ParagraphPlaceholder? placeholder)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text.Add(text);
        if (text.Length != 0)
        {
            _runs.Add(
                new ParagraphTextRun(
                    text,
                    _styles.Count == 0 ? _paragraphTextStyle : _styles.Peek()
                )
                {
                    Placeholder = placeholder,
                }
            );
        }
    }

    public void addPlaceholder(
        double width,
        double height,
        PlaceholderAlignment alignment,
        double scale = 1,
        double? baselineOffset = null,
        TextBaseline? baseline = null
    )
    {
        // Without an offset the placeholder sits on the baseline, as in dart:ui.
        AddRun(
            "\uFFFC",
            new ParagraphPlaceholder(
                width * scale,
                height * scale,
                alignment,
                (baselineOffset ?? height) * scale,
                baseline ?? TextBaseline.alphabetic
            )
        );
        placeholderCount++;
    }

    public Paragraph build()
    {
        var fontSize =
            _runs.Count == 0
                ? _paragraphTextStyle.fontSize ?? 14
                : _runs.Max(run => run.Style.fontSize ?? 14);
        var text = string.Concat(_text);
        var firstRunStyle = _runs.Count == 0 ? _paragraphTextStyle : _runs[0].Style;
        var fontFamily = firstRunStyle.fontFamily ?? _paragraphTextStyle.fontFamily;
        // Paragraph.color is the fallback used by renderers that do not need to
        // inspect individual runs.  Keep it aligned with the effective root run
        // instead of the paragraph-level geometry defaults, which intentionally
        // do not carry a color.
        var color = firstRunStyle.foreground?.color ?? firstRunStyle.color ?? new Color(0xFF000000);
        // An omitted height uses the font's natural ascent/descent. Inventing a
        // multiplier here shifts glyphs such as Switch thumb icons below their
        // em box. Keep the host request nullable; only hostless layout estimates.
        double? lineHeight = _style.height is { } multiplier and not DorotiUiLibrary.kTextHeightNone
            ? fontSize * multiplier
            : null;
        var dispatcher = PlatformDispatcher.current;
        var view = dispatcher?.CurrentInvocationView ?? dispatcher?.implicitView;
        if (view is not null)
        {
            return view.LayoutParagraph(
                new ParagraphRequest(
                    text,
                    double.PositiveInfinity,
                    fontFamily,
                    fontSize,
                    _style.maxLines,
                    color,
                    lineHeight,
                    _style.textAlign,
                    _style.textDirection,
                    _style.locale,
                    _style.ellipsis,
                    _runs.ToArray()
                )
                {
                    DeferLayout = true,
                },
                DorotiUiInvocation.Managed("Doroti.Ui#ParagraphBuilder.build")
            );
        }

        // Unit-level Doroti UI use can intentionally run without a host view.
        var estimate = lineHeight ?? (fontSize * 1.2);
        return new(
            text,
            0,
            estimate,
            fontSize,
            _style.maxLines,
            fontFamily,
            color,
            textRuns: _runs
                .Select(run => run with { Placeholder = run.Placeholder?.Measure(estimate * 0.8, estimate * 0.2) })
                .ToArray()
        );
    }
}

public sealed record LineMetrics(
    bool hardBreak,
    double ascent,
    double descent,
    double unscaledAscent,
    double height,
    double width,
    double left,
    double baseline,
    long lineNumber
);

public sealed record GlyphInfo(
    Rect graphemeClusterLayoutBounds,
    TextRange graphemeClusterCodeUnitRange,
    TextDirection writingDirection
);

public abstract record StringAttribute(TextRange range)
{
    public StringAttribute copy(TextRange? range = null) =>
        this switch
        {
            LocaleStringAttribute locale => new LocaleStringAttribute(
                range ?? this.range,
                locale.locale
            ),
            SpellOutStringAttribute => new SpellOutStringAttribute(range ?? this.range),
            _ => throw new InvalidOperationException(
                $"Unsupported string attribute type {GetType().Name}."
            ),
        };
}

public sealed record LocaleStringAttribute(TextRange range, Locale locale) : StringAttribute(range);

public sealed record SpellOutStringAttribute(TextRange range) : StringAttribute(range);
