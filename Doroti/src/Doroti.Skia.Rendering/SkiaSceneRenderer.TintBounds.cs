using Doroti.Ui;
using SkiaSharp;

namespace Doroti.Skia.Rendering;

public sealed partial class SkiaSceneRenderer
{
    // A srcATop tint leaves transparent black transparent. Limit its isolated
    // layer to the drawn pixels while retaining group blending at AA edges.
    internal bool TrySaveBoundedTint(SKCanvas canvas, SKPaint paint, IReadOnlyList<SceneCommand> source,
        int start, int end)
    {
        var matrix = canvas.TotalMatrix;
        var pop = FindMatchingPop(source, start, end);
        var coverage = SKRect.Empty;
        if (!AccumulateTintBounds(source, start + 1, pop, matrix, ref coverage, 0) || coverage.IsEmpty)
            return false;

        // AA/filter sampling reaches neighboring device pixels. Apply the clip
        // in device space, including under rotation or perspective.
        coverage.Inflate(2, 2);
        coverage = SKRect.Intersect(coverage, canvas.DeviceClipBounds);
        canvas.Save();
        canvas.ResetMatrix();
        canvas.ClipRect(new SKRect(MathF.Floor(coverage.Left), MathF.Floor(coverage.Top),
            MathF.Ceiling(coverage.Right), MathF.Ceiling(coverage.Bottom)), antialias: false);
        canvas.SetMatrix(matrix);
        canvas.SaveLayer(paint);
        return true;
    }

    private bool AccumulateTintBounds(IReadOnlyList<SceneCommand> commands, int start, int end,
        SKMatrix matrix, ref SKRect coverage, int depth)
    {
        if (depth > 32) return false;
        for (var i = start; i < end; i++)
        {
            var command = commands[i];
            if (command.HostPayload is ScenePicturePayload picture)
            {
                var local = TintPictureBounds(picture);
                if (!local.HasValue) return false;
                if (local.Value.IsEmpty) continue;
                var pictureMatrix = SKMatrix.Concat(matrix,
                    SKMatrix.CreateTranslation((float)picture.Offset.dx, (float)picture.Offset.dy));
                if (!TryMapPaintBounds(pictureMatrix, local.Value, out var device)) return false;
                coverage = SKRect.Union(coverage, device);
                continue;
            }
            if (command.HostPayload is SceneRetainedPayload retained)
            {
                if (!AccumulateTintBounds(retained.Commands, 0, retained.Commands.Count, matrix, ref coverage, depth + 1))
                    return false;
                continue;
            }

            var childMatrix = matrix;
            switch (command.HostPayload)
            {
                case SceneOffsetPayload offset:
                    childMatrix = SKMatrix.Concat(matrix, SKMatrix.CreateTranslation((float)offset.Dx, (float)offset.Dy));
                    break;
                case SceneTransformPayload transform:
                    childMatrix = SKMatrix.Concat(matrix, ToMatrix(transform.Matrix4));
                    break;
                case SceneClipRectPayload or SceneClipRRectPayload or SceneClipPathPayload or SceneClipRSuperellipsePayload:
                    break; // Ignoring a clip overestimates coverage.
                default:
                    return false;
            }
            var pop = FindMatchingPop(commands, i, end);
            if (!AccumulateTintBounds(commands, i + 1, pop, childMatrix, ref coverage, depth + 1)) return false;
            i = pop;
        }
        return true;
    }

    private static bool TryMapPaintBounds(SKMatrix matrix, SKRect rect, out SKRect device)
    {
        device = default;
        // w is affine across the rectangle. At or across the projection plane
        // the four divided corners cannot bound the visible drawing.
        var minW = matrix.Persp2 + Math.Min(matrix.Persp0 * rect.Left, matrix.Persp0 * rect.Right)
            + Math.Min(matrix.Persp1 * rect.Top, matrix.Persp1 * rect.Bottom);
        if (!(minW > 0.0001f) || !float.IsFinite(minW)) return false;
        device = matrix.MapRect(rect);
        return IsFinite(device) && !device.IsEmpty;
    }

    private SKRect? TintPictureBounds(ScenePicturePayload picture)
    {
        // Frozen scenes copy command storage. Reuse the bounded native picture
        // cache's recording identity and lifetime for this local-space analysis.
        _pictureCommandCache.TryGetValue(picture.SnapshotIdentity, out var entry);
        if (entry is { TintBoundsChecked: true }) return entry.TintBounds;
        var bounds = MeasureTintPicture(picture.Commands);
        if (entry is not null)
        {
            entry.TintBounds = bounds;
            entry.TintBoundsChecked = true;
        }
        return bounds;
    }

    private static SKRect? MeasureTintPicture(IReadOnlyList<PathCommand> commands)
    {
        var bounds = SKRect.Empty;
        foreach (var command in commands)
        {
            SKRect rect;
            switch (command.HostPayload)
            {
                case CanvasImagePayload image when image.Paint.MaskFilter is null:
                    rect = ToRect(image.Destination);
                    break;
                case CanvasRectPayload box when box.Paint is { Style: PaintingStyle.fill, MaskFilter: null }:
                    rect = ToRect(box.Rect);
                    break;
                case CanvasRRectPayload rounded when rounded.Paint is { Style: PaintingStyle.fill, MaskFilter: null }:
                    rect = ToRect(rounded.RRect.outerRect);
                    break;
                case CanvasPathPayload path when path.Paint is { Style: PaintingStyle.fill, MaskFilter: null }:
                    using (var skPath = ToPath(path.Path)) rect = skPath.Bounds;
                    break;
                default:
                    if (command.Operation is "save" or "restore" or "clipRect" or "clipRRect" or "clipPath" or "clipRSuperellipse")
                        continue;
                    // Stroke and blur outsets, picture-local transforms, text,
                    // unbounded paint and nested effects retain the original layer.
                    return null;
            }
            if (!IsFinite(rect) || rect.Right < rect.Left || rect.Bottom < rect.Top) return null;
            if (!rect.IsEmpty) bounds = SKRect.Union(bounds, rect);
        }
        return bounds;
    }
}
