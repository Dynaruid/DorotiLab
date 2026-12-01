using Doroti.Framework.Animation;

namespace DorotiCarouselApp.Views.Components;

internal static class RecordPreviewAsset
{
    internal const string Path = "home/record-box-albums.webp";
    internal const int Width = 280;
    internal const int Height = 360;
    internal const int PixelsPerUnit = 4;
}

internal readonly record struct RecordSleevePose(double Scale, double Y, double Pitch, double TintOpacity)
{
    internal const double Perspective = 0.0015;
    internal const double Radius = 12;
    internal const uint TintColor = 0xff231b32;
    internal const uint BorderColor = 0x62ffffff;
    internal const double BorderWidth = 2;

    internal static RecordSleevePose At(double ratio, double size, double height)
    {
        var progress = Math.Clamp((ratio + 1) / 2, 0, 1);
        return new(
            0.75 + 0.25 * Curves.fastEaseInToSlowEaseOut.transform(progress),
            (height - size) * (Curves.easeIn.transform(progress) - 0.5) + size * 0.5 * progress,
            Math.Clamp((-0.15 + 0.65 * progress) * Math.PI, -0.15 * Math.PI, 82 * Math.PI / 180),
            0.5 * (1 - progress));
    }
}
