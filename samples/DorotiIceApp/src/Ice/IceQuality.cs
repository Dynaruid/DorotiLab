namespace DorotiIceApp;

internal enum IceQuality { Low, Medium, High }

internal sealed record IceSettings(bool Enabled = true, double Thickness = .67, double Frost = .74,
    double Refreeze = .5, IceQuality Quality = IceQuality.High)
{
    public static IceSettings Default => new(Quality: OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()
        ? IceQuality.Low : OperatingSystem.IsWindows() ? IceQuality.Medium : IceQuality.High);

    public int Samples => Quality switch { IceQuality.Low => 1, IceQuality.Medium => 5, _ => 9 };
    public int Limit => Quality switch { IceQuality.Low => 2, IceQuality.Medium => 4, _ => 8 };
}
