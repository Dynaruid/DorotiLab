using Doroti.Framework;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using DorotiCarouselApp.Models;
using Image = Doroti.Framework.Widgets.Image;

namespace DorotiCarouselApp.Views.Components;

internal static class CarouselArtwork
{
    private static readonly Color RecordBackground = new(RecordSleevePose.TintColor);
    private static readonly BorderRadius RecordCorners = BorderRadius.CreateCircular(RecordSleevePose.Radius);
    public static readonly Alignment Center = new(0, -0.16);

    public static BoxDecoration Stage(DemoKind demo)
    {
        var color = demo switch
        {
            DemoKind.CoverSlider => new Color(0xff6e4b3b),
            DemoKind.CircularMenu => new Color(0xff48563b),
            DemoKind.CardDeck => new Color(0xff604765),
            DemoKind.DigitalWallet => new Color(0xff3d516d),
            DemoKind.RecordBox => new Color(0xff53406b),
            _ => throw new ArgumentOutOfRangeException(nameof(demo)),
        };
        return new BoxDecoration(gradient: new RadialGradient(center: Center, radius: 0.88,
            colors: [color, CarouselChrome.Background]));
    }

    public static Widget Photo(string path, double width, double height, double radius, Widget? child = null,
        double imageScale = 1) =>
        new Builder(builder: context => new Container(key: new ValueKey<string>("photo:" + path), width: width, height: height,
            decoration: new BoxDecoration(image: new DecorationImage(
                image: CarouselImageProvider.For(context, path, width * imageScale, height * imageScale), fit: BoxFit.cover),
                borderRadius: BorderRadius.CreateCircular(radius)), child: child));

    public static Widget Picture(string path, double? width = null, double? height = null, BoxFit fit = BoxFit.contain) =>
        new LayoutBuilder(builder: (context, box) => new Image(
            image: CarouselImageProvider.For(context, path, width ?? box.maxWidth, height ?? box.maxHeight, fit),
            width: width, height: height, fit: fit));

    public static Widget Preview(DemoKind demo) => new LayoutBuilder(builder: (_, box) => new CarouselImageScale(
        Math.Min(box.maxWidth / 420, box.maxHeight / 360), child:
        new FittedBox(fit: BoxFit.contain, child: new SizedBox(width: 420, height: 360, child: new Stack(
            alignment: Alignment.center, children: PreviewTiles(demo))))));

    private static List<Widget> PreviewTiles(DemoKind demo) => demo switch
    {
        DemoKind.CoverSlider =>
        [
            Move(PreviewTile(CarouselCatalog.FoodSections[0].Photos[0].ImagePath, 168, 238), -108, 22, rotate: -0.16),
            Move(PreviewTile(CarouselCatalog.FoodSections[1].Photos[2].ImagePath, 168, 238), 108, 22, rotate: 0.16),
            Move(PreviewTile(CarouselCatalog.FoodSections[1].Photos[1].ImagePath, 204, 288), 0, -8),
        ],
        DemoKind.CircularMenu =>
        [
            Burger(CarouselCatalog.BurgerLayers.Where(layer => layer.IsFixed || layer.InitiallyAdded), 306),
            Move(Picture(CarouselCatalog.Toppings[0].IconPath, width: 74, height: 74), -151, 72),
            Move(Picture(CarouselCatalog.Toppings[1].IconPath, width: 60, height: 60), 146, -58),
        ],
        DemoKind.CardDeck =>
        [
            Move(PreviewTile(CarouselCatalog.Cards[4], 190, 285, 14), -66, 16, rotate: -0.2),
            Move(PreviewTile(CarouselCatalog.Cards[8], 190, 285, 14), 66, 16, rotate: 0.2),
            PreviewTile(CarouselCatalog.Cards[13], 206, 309, 14),
        ],
        DemoKind.DigitalWallet =>
        [
            Move(PreviewTile(CarouselCatalog.WalletAccounts[2].ImagePath, 330, 206), 24, -51, rotate: 0.09),
            Move(PreviewTile(CarouselCatalog.WalletAccounts[1].ImagePath, 330, 206), 12, -14, rotate: 0.04),
            Move(PreviewTile(CarouselCatalog.WalletAccounts[0].ImagePath, 330, 206,
                child: WalletFace(CarouselCatalog.WalletAccounts[0], 0)), 0, 33),
        ],
        DemoKind.RecordBox => [new Builder(builder: RecordPreview)],
        _ => throw new ArgumentOutOfRangeException(nameof(demo)),
    };

    private static Widget RecordPreview(BuildContext context)
    {
        var pixels = RecordPreviewAsset.Width * CarouselImageScale.PhysicalScaleOf(context);
        var cacheWidth = Math.Min(RecordPreviewAsset.Width * RecordPreviewAsset.PixelsPerUnit,
            CarouselImageProvider.Bucket(pixels));
        return new Image(image: new ResizeImage(CarouselAssets.Image(RecordPreviewAsset.Path), width: cacheWidth),
            width: RecordPreviewAsset.Width, height: RecordPreviewAsset.Height, fit: BoxFit.contain,
            gaplessPlayback: true);
    }

    public static Widget Burger(IEnumerable<BurgerLayer> layers, double size) => new SizedBox(width: size, height: size,
        child: new Stack(fit: StackFit.expand, children: layers.Select(layer => Picture(layer.ImagePath)).ToList()));

    public static Widget WalletFace(WalletAccount account, int index) => new DecoratedBox(
        decoration: new BoxDecoration(borderRadius: BorderRadius.CreateCircular(20), gradient: new LinearGradient(
            begin: Alignment.topLeft, end: Alignment.bottomRight,
            colors: [new Color(0x33000000), new Color(0xa6000000)])),
        child: new FittedBox(fit: BoxFit.contain, child: new SizedBox(width: 400, height: 250,
            child: new Padding(padding: EdgeInsets.CreateAll(24), child: new Column(
                crossAxisAlignment: CrossAxisAlignment.start, children:
                [
                    new Row(children: [new Expanded(child: CarouselChrome.Label(account.Name, 22, FontWeight.w600)),
                        CarouselChrome.Label($"{index + 1:00}", 13)]),
                    new Spacer(), CarouselChrome.Label(account.HasRewardPoints ? "REWARD POINTS" : "AVAILABLE BALANCE",
                        11, FontWeight.w600, CarouselChrome.Muted, 1.7),
                    new SizedBox(height: 7), CarouselChrome.Label(account.Balance, 35, FontWeight.w600, spacing: -0.7),
                    new SizedBox(height: 13), CarouselChrome.Label($"••••  {account.CardSuffix}", 14,
                        color: CarouselChrome.Ink, spacing: 2),
                ])))));

    private static Widget PreviewTile(string path, double width, double height, double radius = 18, Widget? child = null) =>
        new Container(decoration: new BoxDecoration(borderRadius: BorderRadius.CreateCircular(radius),
            boxShadow: [new BoxShadow(color: new Color(0x20000000), offset: new Offset(0, 12), blurRadius: 22)]),
            child: Photo(path, width, height, radius, child));

    // Bound the nearest edge's projective magnification, even on tall/wide viewports.
    public static double PerspectiveImageScale(double extent) =>
        1 / Math.Max(0.25, 1 - extent * RecordSleevePose.Perspective / 2);

    public static Widget RecordSleeve(string path, double size) => Photo(path, size, size, RecordSleevePose.Radius,
        child: new ClipRRect(borderRadius: RecordCorners, child: new Container(
            decoration: new BoxDecoration(
                border: new Border(top: new BorderSide(color: new Color(RecordSleevePose.BorderColor), width: RecordSleevePose.BorderWidth))))),
        imageScale: PerspectiveImageScale(size));

    public static Widget RecordLayer(Widget child, double ratio, double size, double height)
    {
        var pose = RecordSleevePose.At(ratio, size, height);
        // T(y) * S(scale) * perspective * Rx(pitch), around the same sleeve center.
        var transform = Matrix4.diagonal3Values(pose.Scale, pose.Scale, 1);
        transform.setEntry(3, 2, RecordSleevePose.Perspective);
        transform.rotateX(pose.Pitch);
        transform.leftTranslateByDouble(0, pose.Y, 0, 1);
        // Each sleeve is an opaque JPEG. Painting the tint over its rounded
        // face also tints the highlight without an offscreen ColorFilter layer.
        return new Transform(transform: transform, alignment: Alignment.center,
            child: new DecoratedBox(position: DecorationPosition.foreground, child: child,
                decoration: new BoxDecoration(color: RecordBackground.withOpacity(pose.TintOpacity),
                    borderRadius: RecordCorners)));
    }

    public static Widget Move(Widget child, double x, double y, double scale = 1, double rotate = 0) =>
        Transform.CreateTranslate(offset: new Offset(x, y), child:
            Transform.CreateRotate(angle: rotate, child: Transform.CreateScale(scale: scale, child: child)));

    public static Widget Blur(Widget child, double sigma) =>
        new ImageFiltered(enabled: sigma > 0.5, imageFilter: new ImageFilter(sigmaX: sigma, sigmaY: sigma), child: child);

    public static Widget Flip(Widget child, double radians)
    {
        var matrix = Matrix4.identity();
        matrix.setEntry(3, 2, 0.0015);
        matrix.rotateY(radians);
        return new Transform(transform: matrix, alignment: Alignment.center, child: child);
    }
}
