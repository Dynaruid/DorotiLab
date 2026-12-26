using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Material;
using Doroti.Riverpod;
using Doroti.Ui;
using DorotiCarouselApp.ViewModels;
using DorotiCarouselApp.Views;
using DorotiCarouselApp.Views.Components;
using DorotiCarouselApp.Views.Demos;

namespace DorotiCarouselApp;

public sealed class CarouselGallery : StatelessWidget
{
    public override Widget build(BuildContext context) => new ProviderScope(child: new MaterialApp(
        title: App.Title, debugShowCheckedModeBanner: false,
        scrollBehavior: new MaterialScrollBehavior().copyWith(scrollbars: false,
            dragDevices: [PointerDeviceKind.touch, PointerDeviceKind.mouse, PointerDeviceKind.stylus, PointerDeviceKind.trackpad]),
        theme: ThemeData.CreateDark().copyWith(scaffoldBackgroundColor: CarouselChrome.Background),
        home: new AnnotatedRegion<SystemUiOverlayStyle>(
            value: SystemUiOverlayStyle.light.copyWith(
                statusBarColor: new Color(0x00000000), systemNavigationBarColor: new Color(0x00000000),
                systemStatusBarContrastEnforced: false, systemNavigationBarContrastEnforced: false),
            child: new Scaffold(body: new Consumer(BuildPage)))));

    private static Widget BuildPage(BuildContext context, WidgetRef reference)
    {
        var gallery = reference.Read(CarouselProviders.Gallery);
        var demo = reference.Watch(CarouselProviders.Route);
        var page = demo is null
            ? new HomeCarouselView(gallery.Home, gallery.OpenDemo)
            : (Widget)new ProviderScope(
                child: BuildDemo(demo),
                overrides: [CarouselProviders.CurrentDemo.OverrideWithValue(demo)]);

        return new Stack(fit: StackFit.expand, children:
        [
            new KeyedSubtree(key: new ObjectKey((object?)demo ?? gallery.Home), child: page),
            CarouselChrome.Floating(Alignment.topLeft, Header(context, demo, gallery.ReturnToGallery)),
        ]);
    }

    private static Widget Header(BuildContext context, DemoViewModel? demo, Action goBack)
    {
        if (demo is null)
            return CarouselChrome.Capsule(CarouselChrome.Button("Carousel Gallery",
                () => AppInfoDialog.Show(context), "app-info", Icons.view_carousel_outlined));

        return new Row(children:
        [
            CarouselChrome.Capsule(CarouselChrome.Button("Gallery", goBack, "back", Icons.arrow_back)),
            new SizedBox(width: 12),
            new Expanded(child: new Align(alignment: Alignment.centerRight, heightFactor: 1,
                child: CarouselChrome.CapsuleLabel(demo.Demo.Title))),
        ]);
    }

    private static Widget BuildDemo(DemoViewModel demo) => demo switch
    {
        CoverSliderViewModel => new Consumer((_, reference) =>
            new CoverSliderView((CoverSliderViewModel)reference.Watch(CarouselProviders.CurrentDemo))),
        CircularMenuViewModel menu => new CircularMenuView(menu),
        CardDeckViewModel deck => new CardDeckView(deck),
        DigitalWalletViewModel wallet => new DigitalWalletView(wallet),
        RecordBoxViewModel records => new RecordBoxView(records),
        _ => throw new ArgumentOutOfRangeException(nameof(demo)),
    };
}
