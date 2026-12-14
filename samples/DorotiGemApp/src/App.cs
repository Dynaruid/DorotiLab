using Doroti.Framework;
using Doroti.Framework.Widgets;
using Doroti.Hosting;
using Doroti.Material;
using Doroti.Runtime;
using Doroti.Ui;

namespace DorotiGemApp;

public static class App
{
    public static Func<IDorotiViewEntrypoint> Definition => () => new DorotiWidgetEntrypoint(
        () => new MaterialApp(title: "Lapidary", debugShowCheckedModeBanner: false,
            scrollBehavior: new ScrollBehavior().copyWith(scrollbars: false,
                dragDevices: [PointerDeviceKind.touch, PointerDeviceKind.mouse, PointerDeviceKind.stylus, PointerDeviceKind.trackpad]),
            theme: ThemeData.CreateDark().copyWith(scaffoldBackgroundColor: new Color(0xff17100c)),
            home: new Scaffold(body: new GemScreen())), LoadFonts);

    public static DorotiViewConfiguration ViewConfiguration { get; } = new(
        "Lapidary", new Size(1080, 760), new Color(0xff17100c), new Color(0xff17100c),
        terminateAfterLastWindowClosed: true);

    private static async Task LoadFonts()
    {
        foreach (var style in new[] { "Semibold", "It", "Regular" })
        {
            using var stream = typeof(App).Assembly.GetManifestResourceStream($"Gem.SourceSerif4-{style}.ttf")!;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            await DorotiUiLibrary.loadFontFromList(new Uint8List(bytes.ToArray()), fontFamily: "Source Serif 4");
        }
    }
}
