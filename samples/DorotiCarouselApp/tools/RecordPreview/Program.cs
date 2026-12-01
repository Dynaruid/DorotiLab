using DorotiCarouselApp.Models;
using DorotiCarouselApp.Views.Components;
using SkiaSharp;

// Run from the repository root. Only the album portion of the 420 x 360 stage
// is stored. The home widget centers these 280 units in the same stage.
var assets = Path.GetFullPath("samples/DorotiCarouselApp/assets/images");
const int width = RecordPreviewAsset.Width, height = RecordPreviewAsset.Height;
const int pixelsPerUnit = RecordPreviewAsset.PixelsPerUnit;
const float size = 226;
using var surface = SKSurface.Create(new SKImageInfo(width * pixelsPerUnit, height * pixelsPerUnit));
var canvas = surface.Canvas;
canvas.Clear(SKColors.Transparent);
canvas.Scale(pixelsPerUnit);
var rect = SKRect.Create(size, size);
using var corners = new SKRoundRect(rect, (float)RecordSleevePose.Radius);
using var paint = new SKPaint { IsAntialias = true };
for (var distance = -4; distance <= 4; distance++)
{
    var albums = CarouselCatalog.Albums;
    var album = albums[(distance + albums.Count + 1) % albums.Count];
    using var image = SKImage.FromEncodedData(Path.Combine(assets, album));
    var pose = RecordSleevePose.At(distance / 4.5, size, 330);
    canvas.Save();
    canvas.Translate(width / 2f, height / 2f + (float)pose.Y);
    canvas.Scale((float)pose.Scale);
    var camera = SKMatrix.Identity;
    camera.ScaleY = (float)Math.Cos(pose.Pitch);
    camera.Persp1 = (float)(RecordSleevePose.Perspective * Math.Sin(pose.Pitch));
    canvas.Concat(camera);
    canvas.Translate(-size / 2, -size / 2);
    canvas.ClipRoundRect(corners, antialias: true);
    var side = Math.Min(image.Width, image.Height);
    var crop = SKRect.Create((image.Width - side) / 2f, (image.Height - side) / 2f, side, side);
    canvas.DrawImage(image, crop, rect, new SKSamplingOptions(SKFilterMode.Linear));
    paint.Color = new SKColor(RecordSleevePose.BorderColor);
    canvas.DrawRect(SKRect.Create(size, (float)RecordSleevePose.BorderWidth), paint);
    paint.Color = new SKColor(RecordSleevePose.TintColor).WithAlpha((byte)Math.Round(255 * pose.TintOpacity));
    canvas.DrawRect(rect, paint);
    canvas.Restore();
}
using var preview = surface.Snapshot();
using var encoded = preview.Encode(SKEncodedImageFormat.Webp, 94);
using var output = File.Create(Path.Combine(assets, RecordPreviewAsset.Path));
encoded.SaveTo(output);
