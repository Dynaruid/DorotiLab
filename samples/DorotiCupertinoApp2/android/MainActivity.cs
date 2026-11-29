using Android.App;
using Android.Content.PM;
using Microsoft.Maui;

namespace DorotiCupertinoApp2.Android;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize
        | ConfigChanges.Orientation
        | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.Density
)]
public sealed class MainActivity : Doroti.Host.Maui.DorotiMauiActivity
{
}
