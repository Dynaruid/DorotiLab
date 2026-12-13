using Doroti.Framework;
using Doroti.Framework.Widgets;
using Doroti.Hosting;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;

namespace DorotiIceApp;

public static class App
{
    public static Func<IDorotiViewEntrypoint> Definition => () => new DorotiWidgetEntrypoint(
        () => new MaterialApp(title: "Thin ice", debugShowCheckedModeBanner: false,
            scrollBehavior: new ScrollBehavior().copyWith(scrollbars: false,
                dragDevices: [PointerDeviceKind.touch, PointerDeviceKind.mouse, PointerDeviceKind.stylus, PointerDeviceKind.trackpad]),
            theme: ThemeData.CreateDark().copyWith(scaffoldBackgroundColor: Typography.Night),
            home: new Scaffold(body: new IceScreen())), LoadFonts);

    public static DorotiViewConfiguration ViewConfiguration { get; } = new(
        "Thin ice", new Size(1080, 760), new Color(0xff05090e), new Color(0xff0b1522),
        terminateAfterLastWindowClosed: true);

    /// <summary>Lets the reduced-motion composition be checked where the system setting is out of reach.</summary>
    internal static bool ReducedMotion { get; } = Environment.GetEnvironmentVariable("DOROTI_ICE_REDUCED_MOTION") == "1";

    private static async Task LoadFonts()
    {
        foreach (var weight in new[] { "medium", "bold", "regular" })
        {
            using var stream = typeof(App).Assembly.GetManifestResourceStream($"Ice.Roboto-{weight}.ttf")!;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            await DorotiUiLibrary.loadFontFromList(new Uint8List(bytes.ToArray()), fontFamily: "Roboto");
        }
    }
}
