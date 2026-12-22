using Doroti.Ui;
using SkiaSharp;
using UiPath = Doroti.Ui.Path;

namespace Doroti.Skia.Rendering;

/// <summary>Path operations on the same Skia path that the renderer draws.</summary>
internal sealed class SkiaPathGeometry : IPathGeometry
{
    private static readonly SkiaPathGeometry Instance = new();

    private SkiaPathGeometry() { }

    internal static void Register() => PathGeometry.Register(Instance);

    public Rect Bounds(UiPath path)
    {
        using var native = SkiaSceneRenderer.ToPath(path);
        var bounds = native.Bounds;
        return Rect.fromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
    }

    public bool Contains(UiPath path, Offset point)
    {
        using var native = SkiaSceneRenderer.ToPath(path);
        return native.Contains((float)point.dx, (float)point.dy);
    }

    public UiPath Transform(UiPath path, IReadOnlyList<double> matrix4)
    {
        using var native = SkiaSceneRenderer.ToPath(path);
        native.Transform(SkiaSceneRenderer.ToMatrix(matrix4));
        return FromNative(native);
    }

    public UiPath? Combine(PathOperation operation, UiPath path1, UiPath path2)
    {
        using var first = SkiaSceneRenderer.ToPath(path1);
        using var second = SkiaSceneRenderer.ToPath(path2);
        using var result = first.Op(
            second,
            operation switch
            {
                PathOperation.difference => SKPathOp.Difference,
                PathOperation.intersect => SKPathOp.Intersect,
                PathOperation.union => SKPathOp.Union,
                PathOperation.xor => SKPathOp.Xor,
                PathOperation.reverseDifference => SKPathOp.ReverseDifference,
                _ => throw new ArgumentOutOfRangeException(nameof(operation)),
            }
        );
        return result is null ? null : FromNative(result);
    }

    private static UiPath FromNative(SKPath native)
    {
        var path = new UiPath
        {
            fillType =
                native.FillType == SKPathFillType.EvenOdd
                    ? PathFillType.evenOdd
                    : PathFillType.nonZero,
        };
        using var iterator = native.CreateRawIterator();
        Span<SKPoint> p = stackalloc SKPoint[4];
        // Except for a move, the first point is the end of the previous segment.
        for (SKPathVerb verb; (verb = iterator.Next(p)) != SKPathVerb.Done; )
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    path.moveTo(p[0].X, p[0].Y);
                    break;
                case SKPathVerb.Line:
                    path.lineTo(p[1].X, p[1].Y);
                    break;
                case SKPathVerb.Quad:
                    path.quadraticBezierTo(p[1].X, p[1].Y, p[2].X, p[2].Y);
                    break;
                case SKPathVerb.Conic:
                    path.conicTo(p[1].X, p[1].Y, p[2].X, p[2].Y, iterator.ConicWeight());
                    break;
                case SKPathVerb.Cubic:
                    path.cubicTo(p[1].X, p[1].Y, p[2].X, p[2].Y, p[3].X, p[3].Y);
                    break;
                case SKPathVerb.Close:
                    path.close();
                    break;
            }
        }
        return path;
    }
}
