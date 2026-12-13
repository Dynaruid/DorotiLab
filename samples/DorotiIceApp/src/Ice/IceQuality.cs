namespace DorotiIceApp;

internal enum IceQuality { Low, Medium, High }

internal sealed record IceSettings(bool Lit = true, bool FlameMotion = true, bool Enabled = true,
    double Thickness = .67, double Frost = .74, double Refreeze = .5, IceQuality Quality = IceQuality.High)
{
    public static IceSettings Default => new(Quality: OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()
        ? IceQuality.Low : OperatingSystem.IsWindows() ? IceQuality.Medium : IceQuality.High);
}
