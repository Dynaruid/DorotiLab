using System.Reflection;
using Doroti.Skia.Rendering;
using Doroti.Ui;
using SkiaSharp;

// Canvas clips recorded into a picture keep their clip operation and edge mode
// when the renderer plays them back.
internal static class ClipPictureRegression
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run()
    {
        using var renderer = new SkiaSceneRenderer(1, new ShadowPictureRegression.Host(), null, null, "test", "test", "test");
        var draw = typeof(SkiaSceneRenderer).GetMethod("DrawPicture", Members)!
            .CreateDelegate<Action<SKCanvas, IReadOnlyList<CanvasCommand>>>(renderer);
        var clip = Rect.fromLTRB(10.5, 10.5, 40.5, 40.5);
        using (var hard = Render(c => c.clipRect(clip, doAntiAlias: false)))
            Check(Partial(hard) == 0, "a hard-edged canvas clip leaves no partly covered pixels");
        using (var hard = Render(c => c.clipRect(clip, Clip.hardEdge)))
            Check(Partial(hard) == 0, "Clip.hardEdge on a canvas clip leaves no partly covered pixels");
        using (var soft = Render(c => c.clipRect(clip)))
            Check(Partial(soft) > 0, "the default canvas clip stays antialiased");
        using (var outside = Render(c => c.clipRect(clip, ClipOp.difference, doAntiAlias: false)))
        {
            Check(outside.GetPixel(25, 25).Alpha == 0, "a difference clip removes its own rect");
            Check(outside.GetPixel(5, 5).Alpha == 255, "a difference clip keeps what lies outside it");
        }
        Console.WriteLine("Canvas clip playback: 4 cases passed.");

        SKBitmap Render(Action<Canvas> clipWith)
        {
            var recorder = new PictureRecorder();
            var canvas = new Canvas(recorder);
            // A perspective transform, as a turning page uses.
            canvas.transform([1, 0, 0, .0004, 0, 1, 0, .0002, 0, 0, 1, 0, 0, 0, 0, 1]);
            clipWith(canvas);
            canvas.drawRect(Rect.fromLTWH(0, 0, 50, 50), new Paint { color = new Color(0xff000000) });
            using var picture = recorder.endRecording();
            var bitmap = new SKBitmap(50, 50, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var target = new SKCanvas(bitmap);
            target.Clear(SKColors.Transparent);
            draw(target, picture.Commands);
            return bitmap;
        }
    }

    private static int Partial(SKBitmap bitmap)
    {
        int count = 0;
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).Alpha is > 0 and < 255) count++;
        return count;
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
