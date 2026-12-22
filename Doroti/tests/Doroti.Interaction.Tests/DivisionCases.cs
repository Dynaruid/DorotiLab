using Doroti.Framework.Animation;
using Doroti.Framework.Painting;
using Doroti.Framework.Physics;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using C = Doroti.Cupertino;
using M = Doroti.Material;
using Size = Doroti.Ui.Size;

/// <summary>Divisions of two integers, which are fractions in Dart and whole numbers in C#.</summary>
internal static class DivisionCases
{
    internal static readonly (string, Action)[] All =
    [
        ("divisions: a spring shorter than a second moves", Spring),
        ("divisions: a repeating animation keeps a period that is not whole seconds", Repeat),
        ("divisions: a color has a hue, a saturation and a lightness", Colors),
        ("divisions: constants that are fractions", Constants),
        ("divisions: averages and sizes are not cut off", Averages),
        ("divisions: a weighted carousel moves to an item", Carousel),
    ];

    private static void Spring()
    {
        var spring = SpringDescription.CreateWithDurationAndBounce(Duration.Create(milliseconds: 500));
        Check.Near(4 * Math.PI * Math.PI / 0.25, spring.stiffness, "stiffness for half a second", 0.001);
        Check.Equal(500L, spring.duration.inMilliseconds, "duration");
        var position = new SpringSimulation(spring, 0, 1, 0).x(0.1);
        Check.That(position is > 0 and < 1, $"it is on its way after 100 ms, at {position}");
    }

    private static void Repeat()
    {
        foreach (var milliseconds in new[] { 500, 1800 })
        {
            using var app = App.Material(new SizedBox());
            var controller = app.Run(() => new AnimationController(vsync: new ConstructorCases.Vsync()));
            app.Run(() => DartRuntimePrimitives.Ignore(controller.repeat(min: 0, max: 1, period: Duration.Create(milliseconds: milliseconds))));
            // The first frame starts the ticker, and each one after it takes a sixtieth of a second.
            app.Pump(16);
            Check.Near(250.0 / milliseconds, controller.value, $"value after 250 of {milliseconds} ms", 0.001);
            app.Run(controller.dispose);
            App.CheckNoErrors("repeating");
        }
    }

    private static void Colors()
    {
        var hsv = HSVColor.CreateFromColor(new Color(0xff336699));
        Check.Near(210, hsv.hue, "hue", 0.001);
        Check.Near(2 / 3.0, hsv.saturation, "saturation", 0.001);
        Check.Near(0.6, hsv.value, "value", 0.001);
        Check.Equal(0xff336699, (long)hsv.toColor().value, "the same color again");
        var hsl = HSLColor.CreateFromColor(new Color(0x80336699));
        Check.Near(0.5, hsl.saturation, "saturation of HSL", 0.001);
        Check.Near(0.4, hsl.lightness, "lightness", 0.001);
        Check.Near(0x80 / 255.0, hsl.alpha, "alpha", 0.001);
    }

    private static void Constants()
    {
        foreach (var (sibling, type, member, expected) in new (Type, string, string, double)[]
        {
            (typeof(M.MenuAnchor), "Menu_anchorLibrary", "_kMenuItemRelativeFadeInDuration", 1 / 2.0),
            (typeof(M.MenuAnchor), "Menu_anchorLibrary", "_kMenuItemRelativeFadeOutDuration", 1 / 3.0),
            (typeof(M.MenuAnchor), "Menu_anchorLibrary", "_kMenuItemRelativeFadeOutDelay", 1 / 3.0),
            (typeof(StretchingOverscrollIndicator), "_StretchController__overscroll_indicator", "_flingVelocityFriction", 1 / 6000.0),
            (typeof(StretchingOverscrollIndicator), "_StretchController__overscroll_indicator", "_absorbImpactVelocityFriction", 1 / 3000.0),
            (typeof(C.CupertinoDatePicker), "Date_pickerLibrary", "_kTimerPickerMagnification", 34 / 32.0),
            (typeof(C.CupertinoSearchTextField), "Search_fieldLibrary", "_kMinHeightBeforeTotalTransparency", 4 / 5.0),
            (typeof(C.CupertinoMenuItem), "_CupertinoMenuItemLabel__menu_anchor", "_kLeadingWidthSlope", -0.311),
            (typeof(C.CupertinoMenuItem), "_CupertinoMenuItemLabel__menu_anchor", "_kLastBaselineToBottomSlope", 0.71),
        })
            Check.Near(expected, Convert.ToDouble(Internal.Static(sibling, type, member)), member, 1e-9);

        // Half of each of these intervals is over at the given time.
        foreach (var (sibling, type, member, time) in new (Type, string, string, double)[]
        {
            (typeof(M.MenuAnchor), "Menu_anchorLibrary", "_kMenuPanelOpacityForwardCurve", 0.05),
            (typeof(M.SearchAnchor), "Search_anchorLibrary", "_kViewFadeOnInterval", 0.25),
            (typeof(M.SearchAnchor), "Search_anchorLibrary", "_kViewIconsFadeOnInterval", 0.25),
            (typeof(M.SearchAnchor), "Search_anchorLibrary", "_kViewDividerFadeOnInterval", 1 / 12.0),
        })
            Check.Near(0.5, ((Curve)Internal.Static(sibling, type, member)!).transform(time), member, 1e-6);
    }

    private static void Averages()
    {
        var stats = Internal.New(typeof(MethodChannel), "_PlatformChannelStats", "channel", "codec", "type");
        foreach (var bytes in new[] { 3L, 4L })
        {
            Internal.Invoke(stats, "addUpStream", bytes);
            Internal.Invoke(stats, "addDownStream", bytes + 1);
        }
        Check.Equal(3.5, Internal.Get(stats, "averageUpPayload"), "average sent");
        Check.Equal(4.5, Internal.Get(stats, "averageDownPayload"), "average received");
        Check.Equal(1600L, new ImageSizeInfo(displaySize: new Size(30, 10), imageSize: new Size(30, 10)).displaySizeInBytes, "bytes of an image with its mipmaps");
    }

    private static void Carousel()
    {
        var controller = new M.CarouselController();
        using var app = App.Material(M.CarouselView.CreateWeighted(controller: controller, flexWeights: [1, 6, 1],
            consumeMaxWeight: false, children: [.. Enumerable.Range(0, 10).Select(i => new Text($"item {i}"))]));
        app.Run(() => DartRuntimePrimitives.Ignore(controller.animateToItem(3, duration: Duration.Create(milliseconds: 100))));
        app.Settle();
        App.CheckNoErrors("moving");
        // An item of weight one takes an eighth of the view, and the third stands behind the first two places.
        Check.That(controller.offset > 0 && Math.Abs(controller.offset % 100) < 0.01, $"offset {controller.offset}");
    }
}
