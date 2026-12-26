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
            scrollBehavior: new MaterialScrollBehavior().copyWith(scrollbars: false,
                dragDevices: [PointerDeviceKind.touch, PointerDeviceKind.mouse, PointerDeviceKind.stylus, PointerDeviceKind.trackpad]),
            theme: ThemeData.CreateLight().copyWith(scaffoldBackgroundColor: new Color(Tone.Oak)),
            home: new Scaffold(body: new GemScreen())), LoadFonts);

    public static DorotiViewConfiguration ViewConfiguration { get; } = new(
        "Lapidary", new Size(1080, 760), new Color(Tone.Oak), new Color(Tone.Oak),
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
