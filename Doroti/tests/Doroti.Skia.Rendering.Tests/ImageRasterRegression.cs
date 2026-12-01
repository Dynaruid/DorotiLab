using Doroti.Skia.Rendering;
using Doroti.Ui;
using SkiaSharp;

internal static class ImageRasterRegression
{
    internal static void Run()
    {
        var target = Rect.fromLTWH(0, 0, 100, 80);
        var source = Rect.fromLTWH(0, 0, 300, 240);
        Check(SkiaSceneRenderer.IsDownscaledImage(SKMatrix.Identity, source, target), "1x minification");
        Check(!SkiaSceneRenderer.IsDownscaledImage(SKMatrix.CreateScale(3, 3), source, target), "native texels at 3x");
        var rotated = SKMatrix.Concat(SKMatrix.CreateRotationDegrees(65), SKMatrix.CreateScale(3, -3));
        Check(!SkiaSceneRenderer.IsDownscaledImage(rotated, source, target), "rotated and mirrored 3x");
        Check(SkiaSceneRenderer.IsDownscaledImage(SKMatrix.CreateScale(1, 3), source, target), "one minified axis");

        using var renderer = new SkiaSceneRenderer(1, new ShadowPictureRegression.Host(), null, null, "test", "test", "test");
        using var stamp = new SKBitmap(8, 8);
        stamp.Erase(new SKColor(248, 150, 80, 207));
        using var encoded = stamp.Encode(SKEncodedImageFormat.Png, 100);
        using var image = renderer.DecodeAsync(encoded.ToArray(), DorotiUiInvocation.Managed("image-test")).AsTask().GetAwaiter().GetResult();
        var recorder = new PictureRecorder();
        var recording = new Canvas(recorder);
        var rect = Rect.fromLTWH(2.125, 4.375, 55.5, 49.5);
        var clip = new Doroti.Ui.Path();
        clip.addRRect(RRect.fromRectAndRadius(rect, Radius.circular(8)));
        recording.save();
        recording.clipPath(clip);
        recording.drawImageRect(image, Rect.fromLTWH(0, 0, 8, 8), rect, new Paint());
        recording.drawRect(Rect.fromLTWH(-3, 4.375, 67, 2), new Paint { color = new Color(0x88ffffff) });
        recording.restore();
        using var picture = recorder.endRecording();
        var child = new SceneBuilder(1);
        var group = child.pushOffset(5.5, 2.25);
        child.addPicture(new Offset(2, 3), picture); // No cull hint is required.
        child.pop();
        using var childScene = child.build();
        const uint tint = 0x87351676;
        var builder = new SceneBuilder(1);
        builder.pushColorFilter(ColorFilter.mode(new Color(tint), BlendMode.srcATop));
        builder.addRetained(group);
        builder.pop();
        using var scene = builder.build();
        using var filter = SKColorFilter.CreateBlendMode(new SKColor(tint), SKBlendMode.SrcATop);
        using var paint = new SKPaint { ColorFilter = filter };
        var perspective = SKMatrix.CreateScale(2.8f, 1.5f);
        perspective.Persp1 = 0.002f;
        foreach (var view in new[] { SKMatrix.Identity, rotated, perspective })
        {
            using var reference = Draw(false);
            using var optimized = Draw(true);
            Check(reference.GetPixelSpan().SequenceEqual(optimized.GetPixelSpan()), "group pixels, clips and projection");
            SKBitmap Draw(bool optimize)
            {
                var bitmap = new SKBitmap(450, 400, SKColorType.Rgba8888, SKAlphaType.Premul);
                using var canvas = new SKCanvas(bitmap);
                canvas.Clear(SKColors.LightBlue);
                canvas.ClipRect(new SKRect(8, 10, 420, 380));
                canvas.Translate(77.375f, 87.125f);
                canvas.Concat(view);
                if (optimize)
                {
                    var saved = canvas.SaveCount;
                    var viewport = canvas.DeviceClipBounds;
                    Check(renderer.TrySaveBoundedTint(canvas, paint, scene.Commands, 0, scene.Commands.Count), "bounded layer selected");
                    Check(canvas.DeviceClipBounds.Width < viewport.Width, "physical layer is narrower than viewport");
                    canvas.RestoreToCount(saved);
                    renderer.DrawPlatformRasterSegment(canvas, scene.Commands, 450, 400);
                }
                else
                {
                    canvas.SaveLayer(paint);
                    renderer.DrawPlatformRasterSegment(canvas, childScene.Commands, 450, 400);
                    canvas.Restore();
                }
                return bitmap;
            }
        }

        using var scratch = new SKBitmap(100, 100);
        using var probe = new SKCanvas(scratch);
        perspective.Persp1 = -0.05f;
        probe.SetMatrix(perspective);
        Check(!renderer.TrySaveBoundedTint(probe, paint, scene.Commands, 0, scene.Commands.Count), "projection plane fallback");
        probe.ResetMatrix();
        var unbounded = new PictureRecorder();
        new Canvas(unbounded).drawPaint(new Paint());
        using var fill = unbounded.endRecording();
        var fillBuilder = new SceneBuilder(1);
        fillBuilder.pushColorFilter(ColorFilter.mode(new Color(tint), BlendMode.srcATop));
        fillBuilder.addPicture(Offset.zero, fill, rect); // A cull hint cannot bound drawPaint.
        fillBuilder.pop();
        using var fillScene = fillBuilder.build();
        Check(!renderer.TrySaveBoundedTint(probe, paint, fillScene.Commands, 0, fillScene.Commands.Count), "unbounded paint fallback");

        var flood = new SceneBuilder(1);
        flood.pushColorFilter(ColorFilter.mode(new Color(tint), BlendMode.src));
        flood.addRetained(group);
        flood.pop();
        using var floodScene = flood.build();
        probe.Clear(SKColors.Transparent);
        renderer.DrawPlatformRasterSegment(probe, floodScene.Commands, 100, 100);
        Check(scratch.GetPixel(99, 99).Alpha == new SKColor(tint).Alpha, "filter that colors transparent pixels fills its clip");
        Console.WriteLine("PASS: physical image sampling, projected tint coverage, pixel equivalence and unbounded fallbacks");
    }

    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException(detail);
    }
}
