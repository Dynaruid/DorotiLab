using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using SkiaSharp;
using M = Doroti.Material;
using Path = Doroti.Ui.Path;
using Size = Doroti.Ui.Size;
using TextStyle = Doroti.Framework.Painting.TextStyle;

/// <summary>
/// What <c>dart:ui</c> computes for paths, colors, shadows and font weights. The expected values
/// follow its source; the path cases also look at the shapes and widgets that use the result.
/// </summary>
internal static class PaintingCases
{
    internal static readonly (string, Action)[] All =
    [
        ("painting: paths combine by each operation", Combine),
        ("painting: a combined path can be moved and combined again", CombineTwice),
        ("painting: a bottom bar has a notch", Notch),
        ("painting: an input border of any shape has a gap", InputGap),
        ("painting: a path is transformed", Transform),
        ("painting: a star turns", Star),
        ("painting: a path is added with an offset and a matrix", AddPath),
        ("painting: bounds include curves", Bounds),
        ("painting: a curve decides what is inside", Contains),
        ("painting: a polygon starts at its first point", Polygon),
        ("painting: a path without a first point starts at the origin", Origin),
        ("painting: a curved clip takes only the taps inside it", CurvedClip),
        ("painting: a rounded superellipse has no corners", SuperellipseCorners),
        ("painting: radii that do not fit are smaller", LargeRadii),
        ("painting: a color fades against null", FadingColor),
        ("painting: opacity rounds like Dart", OpacityRounding),
        ("painting: a missing font weight is normal", Weights),
        ("painting: different font axes switch half way", Axes),
        ("painting: text shadows change gradually", TextShadows),
        ("painting: a shadow without a radius is sharp", SharpShadow),
        ("painting: a text can change only its background, shadow or line", TextParts),
        ("painting: a text can have a gradient or an outline", TextForeground),
        ("painting: text being composed is underlined", ComposedText),
        ("painting: text without a Material has two yellow lines", BareText),
        ("painting: an infinite size stays infinite", Infinite),
        ("painting: a text returns to the height of its font", NaturalHeight),
    ];

    private static readonly Color Red = new(0xffff0000), Blue = new(0xff0000ff);

    // Paths need the renderer that an application's host creates.
    private static void InApp(Action check)
    {
        using var app = App.Material(new SizedBox());
        app.Run(check);
    }

    private static Path Rectangle(double left, double top, double right, double bottom)
    {
        var path = new Path();
        path.addRect(Rect.fromLTRB(left, top, right, bottom));
        return path;
    }

    private static void Same(Rect expected, Rect actual, string message)
    {
        Check.Near(expected.left, actual.left, $"{message}, left", 0.01);
        Check.Near(expected.top, actual.top, $"{message}, top", 0.01);
        Check.Near(expected.right, actual.right, $"{message}, right", 0.01);
        Check.Near(expected.bottom, actual.bottom, $"{message}, bottom", 0.01);
    }

    private static void Combine() => InApp(() =>
    {
        // Only in the first, in both, only in the second, in neither.
        Offset[] points = [new(2, 5), new(7, 5), new(12, 5), new(17, 5)];
        foreach (var (operation, inside) in new (PathOperation, bool[])[]
        {
            (PathOperation.difference, [true, false, false, false]),
            (PathOperation.intersect, [false, true, false, false]),
            (PathOperation.union, [true, true, true, false]),
            (PathOperation.xor, [true, false, true, false]),
            (PathOperation.reverseDifference, [false, false, true, false]),
        })
        {
            var path = DorotiUiLibrary.Path.combine(operation, Rectangle(0, 0, 10, 10), Rectangle(5, 0, 15, 10));
            Check.Sequence(inside, points.Select(path.contains), $"{operation}");
        }
    });

    private static void CombineTwice() => InApp(() =>
    {
        var circle = new Path();
        circle.addOval(Rect.fromLTRB(0, 0, 100, 100));
        var half = DorotiUiLibrary.Path.combine(PathOperation.intersect, circle, Rectangle(0, 0, 100, 50));
        Same(Rect.fromLTRB(0, 0, 100, 50), half.getBounds(), "half a circle");
        var moved = half.shift(new Offset(10, 20));
        Same(Rect.fromLTRB(10, 20, 110, 70), moved.getBounds(), "moved");
        var quarter = DorotiUiLibrary.Path.combine(PathOperation.difference, moved, Rectangle(60, 0, 200, 200));
        Check.Sequence([true, false, false], new Offset[] { new(50, 60), new(70, 60), new(15, 25) }.Select(quarter.contains), "a quarter");
    });

    private static void Notch() => InApp(() =>
    {
        var shape = new AutomaticNotchedShape(new RoundedRectangleBorder(), new CircleBorder());
        var path = shape.getOuterPath(Rect.fromLTRB(0, 0, 200, 50), Rect.fromLTRB(80, -20, 120, 20));
        Check.That(!path.contains(new Offset(100, 10)), "the notch is cut out");
        Check.That(path.contains(new Offset(100, 30)) && path.contains(new Offset(30, 10)), "the bar around it stays");
        Check.That(!path.contains(new Offset(100, -10)), "the button is not part of the bar");
    });

    private static void InputGap() => InApp(() =>
    {
        var border = new M.ShapedInputBorder(shape: new StadiumBorder());
        var path = (Path)Internal.Invoke(border, "_gapBorderPath", Rect.fromLTRB(0, 0, 200, 50), 40.0, 60.0, TextDirection.ltr)!;
        Check.That(!path.contains(new Offset(70, 0.5)), "the top edge is open at the label");
        Check.That(path.contains(new Offset(120, 0.5)) && path.contains(new Offset(70, 5)), "the rest is closed");
    });

    private static void Transform() => InApp(() =>
    {
        var matrix = Matrix4.translationValues(5, 6, 0);
        matrix.multiply(Matrix4.diagonal3Values(2, 3, 1));
        Same(Rect.fromLTRB(5, 6, 25, 66), Rectangle(0, 0, 10, 20).transform(matrix.storage).getBounds(), "scaled and moved");
        Same(Rect.fromLTRB(-20, 0, 0, 10), Rectangle(0, 0, 10, 20).transform(Matrix4.rotationZ(Math.PI / 2).storage).getBounds(), "turned");
        var rounded = new Path { fillType = PathFillType.evenOdd };
        rounded.addRRect(RRect.fromLTRBR(0, 0, 40, 40, Radius.circular(20)));
        var turned = rounded.transform(Matrix4.rotationZ(Math.PI / 4).storage);
        Check.Equal(PathFillType.evenOdd, turned.fillType, "fill type");
        Check.That(turned.contains(new Offset(0, 28.3 + 19)) && !turned.contains(new Offset(0, 28.3 + 21)), "a circle stays a circle");
    });

    private static void Star() => InApp(() =>
    {
        var area = Rect.fromLTRB(0, 0, 100, 100);
        Path Of(double rotation) => new StarBorder(points: 4, innerRadiusRatio: 0.3, rotation: rotation).getOuterPath(area);
        // The upper right corner of the area is empty until an arm turns into it.
        var arm = new Offset(50 + 30, 50 - 30);
        Check.That(!Of(0).contains(arm), "upright");
        Check.That(Of(45).contains(arm), "turned by 45 degrees");
    });

    private static void AddPath() => InApp(() =>
    {
        var path = new Path();
        path.addPath(Rectangle(0, 0, 10, 10), new Offset(100, 200), Matrix4.diagonal3Values(2, 2, 1));
        Same(Rect.fromLTRB(100, 200, 120, 220), path.getBounds(), "the offset is not scaled");
    });

    private static void Bounds() => InApp(() =>
    {
        var curve = new Path();
        curve.moveTo(10, 10);
        curve.quadraticBezierTo(50, 100, 90, 10);
        Same(Rect.fromLTRB(10, 10, 90, 100), curve.getBounds(), "a curve with its control point");
        var arc = new Path();
        arc.addArc(Rect.fromLTRB(0, 0, 100, 100), 0, Math.PI);
        Same(Rect.fromLTRB(0, 50, 100, 100), arc.getBounds(), "half an oval");
        var relative = new Path();
        relative.moveTo(10, 10);
        relative.relativeLineTo(20, 30);
        Same(Rect.fromLTRB(10, 10, 30, 40), relative.getBounds(), "a relative line");
        Same(Rect.zero, new Path().getBounds(), "nothing");
    });

    private static void Contains() => InApp(() =>
    {
        var hill = new Path();
        hill.moveTo(0, 0);
        hill.quadraticBezierTo(50, 100, 100, 0);
        hill.close();
        // The curve reaches half way to its control point.
        Check.Sequence([true, false, false], new Offset[] { new(50, 45), new(50, 55), new(10, 40) }.Select(hill.contains), "under a curve");
        var ring = new Path { fillType = PathFillType.evenOdd };
        ring.addOval(Rect.fromLTRB(0, 0, 100, 100));
        ring.addOval(Rect.fromLTRB(25, 25, 75, 75));
        Check.Sequence([true, false, false], new Offset[] { new(10, 50), new(50, 50), new(5, 5) }.Select(ring.contains), "in a ring");
        var overlap = new Path();
        foreach (var x in new[] { 0.0, 10.0 })
        {
            overlap.moveTo(x, 0);
            overlap.lineTo(x + 20, 0);
            overlap.lineTo(x + 20, 20);
            overlap.lineTo(x, 20);
            overlap.close();
        }
        Check.That(overlap.contains(new Offset(15, 10)), "where two contours overlap");
    });

    private static void Polygon() => InApp(() =>
    {
        var path = new Path();
        path.addPolygon([new Offset(20, 20), new Offset(40, 20), new Offset(40, 40)], true);
        Check.Sequence([PathVerb.MoveTo, PathVerb.LineTo, PathVerb.LineTo, PathVerb.Close], path.Commands.Select(command => command.Verb), "commands");
        var bevel = new BeveledRectangleBorder(borderRadius: BorderRadius.CreateCircular(10));
        Check.Equal(PathVerb.MoveTo, bevel.getOuterPath(Rect.fromLTRB(100, 100, 200, 200)).Commands[0].Verb, "a beveled border");
    });

    private static void Origin() => InApp(() =>
    {
        var line = new Path();
        line.lineTo(10, 0);
        line.lineTo(10, 10);
        Same(Rect.fromLTRB(50, 60, 60, 70), line.shift(new Offset(50, 60)).getBounds(), "the start moves along");
        var both = Rectangle(100, 100, 110, 110);
        both.addPath(line, Offset.zero);
        Check.That(both.contains(new Offset(8, 4)) && !both.contains(new Offset(50, 48)), "an added path is not connected");
    });

    private sealed class Hill : CustomClipper<Path>
    {
        public override Path getClip(Size size)
        {
            var path = new Path();
            path.moveTo(0, 0);
            path.quadraticBezierTo(size.width / 2, size.height * 2, size.width, 0);
            path.close();
            return path;
        }
        public override bool shouldReclip(CustomClipper<Path> oldClipper) => false;
    }

    private static List<Offset> Taps(Func<Widget, Widget> clip, params Offset[] at)
    {
        var taps = new List<Offset>();
        using var app = App.Material(new Align(alignment: Alignment.topLeft, child: new SizedBox(width: 200, height: 100,
            child: clip(new GestureDetector(onTapDown: details => taps.Add(details.globalPosition), child: new ColoredBox(color: Red))))));
        foreach (var point in at)
        {
            app.Tap(point);
            app.Settle();
        }
        return taps;
    }

    private static void CurvedClip() =>
        Check.Sequence([new Offset(100, 90)], Taps(child => new ClipPath(clipper: new Hill(), child: child),
            new Offset(100, 90), new Offset(10, 90), new Offset(190, 90)), "taps");

    private static void SuperellipseCorners() => InApp(() =>
    {
        var shape = new RSuperellipse(new Rect(0, 0, 200, 100), Radius.circular(50));
        Check.Sequence([true, false, false, true, false], new Offset[] { new(100, 50), new(3, 3), new(197, 97), new(100, 1), new(100, 101) }
            .Select(shape.contains), "center, two corners, the top edge, outside");
    });

    private static void LargeRadii() => InApp(() =>
    {
        // Drawn as a circle of radius 50, whatever the radius says.
        var shape = RRect.fromLTRBR(0, 0, 100, 100, Radius.circular(500));
        Check.That(shape.contains(new Offset(50, 2)) && !shape.contains(new Offset(5, 5)), "a circle");
    });

    private static void FadingColor()
    {
        Check.Equal(0x80ff0000, DorotiUiLibrary.Color.lerp(null, Red, 0.5)!.value, "from null");
        Check.Equal(0x40ff0000u, DorotiUiLibrary.Color.lerp(Red, null, 0.75)!.value, "to null");
        Check.Equal(0x80ff0000, Color.lerp(null, Red, 0.5)!.value, "from null, on Color");
        Check.Equal(0xff800080, DorotiUiLibrary.Color.lerp(Red, Blue, 0.5)!.value, "between two colors");
        Check.Equal(0x80ff0000, new Doroti.Framework.Animation.ColorTween(end: Red).transform(0.5)!.value, "a tween without a start");
    }

    private static void OpacityRounding()
    {
        Check.Equal(77, Red.withOpacity(0.3).alpha, "0.3 of 255 is 76.5");
        Check.Equal(179, Red.withValues(alpha: 0.7).alpha, "0.7 of 255 is 178.5");
    }

    private static void Weights()
    {
        Check.Equal(FontWeight.w600, DorotiUiLibrary.FontWeight.lerp(null, FontWeight.w800, 0.5), "from null");
        Check.Equal(FontWeight.w400, DorotiUiLibrary.FontWeight.lerp(FontWeight.w800, null, 1), "to null");
        Check.Equal(FontWeight.w900, DorotiUiLibrary.FontWeight.lerp(FontWeight.w100, FontWeight.w900, 1.5), "beyond the end");
    }

    private static void Axes()
    {
        FontVariation weight = new("wght", 400), width = new("wdth", 100);
        Check.Equal(weight, DorotiUiLibrary.FontVariation.lerp(weight, width, 0.25), "before the middle");
        Check.Equal(width, DorotiUiLibrary.FontVariation.lerp(weight, width, 0.75), "after the middle");
        Check.Equal(new FontVariation("wght", 500), DorotiUiLibrary.FontVariation.lerp(weight, new("wght", 600), 0.5), "the same axis");
    }

    private static void TextShadows()
    {
        TextStyle Style(params Shadow[] shadows) => new(shadows: [.. shadows]);
        var half = TextStyle.lerp(Style(new Shadow(Red, new Offset(2, 0), 4), new Shadow(Red, new Offset(0, 8), 2)),
            Style(new Shadow(Blue, new Offset(4, 2), 8)), 0.25)!.shadows!;
        Check.Sequence([new Offset(2.5, 0.5), new Offset(0, 6)], half.Select(shadow => shadow.offset), "offsets");
        Check.Sequence([5.0, 1.5], half.Select(shadow => shadow.blurRadius), "blur");
        Check.Sequence([0xffbf0040, 0xffff0000], half.Select(shadow => shadow.color.value), "colors");
        var icon = IconThemeData.lerp(new IconThemeData(shadows: []), new IconThemeData(shadows: [new Shadow(Red, new Offset(4, 4), 4)]), 0.5);
        Check.Sequence([2.0], icon.shadows!.Select(shadow => shadow.blurRadius), "an icon's shadow");
    }

    private static void SharpShadow()
    {
        Check.Equal(0.0, new BoxShadow(color: Red).blurSigma, "sigma");
        Check.Equal(0.0, new BoxShadow(color: Red).toPaint().maskFilter?.sigma ?? 0, "blur of the paint");
        Check.Near(10 * 0.57735 + 0.5, new BoxShadow(color: Red, blurRadius: 10).blurSigma, "sigma of a radius", 1e-9);
    }

    // None of these changes the size, so the text is painted again without a new layout.
    private static void TextParts()
    {
        var parts = new ValueNotifier<TextStyle>(new TextStyle());
        using var app = App.Material(new Center(child: new ValueListenableBuilder<TextStyle>(valueListenable: parts, builder: (_, style, _) =>
            new Text("parts", style: new TextStyle(fontSize: 60, color: new Color(0xff000000)).merge(style)))));
        var bounds = app.Bounds(app.Text("parts"));
        Check.Equal((0, 0), Count(), "a plain text");
        Show(new TextStyle(backgroundColor: Red));
        Check.That(Count() is (> 5000, 0), $"a background: {Count()}");
        Show(new TextStyle(shadows: [new Shadow(Blue, new Offset(4, 4), 0)]));
        Check.That(Count() is (0, > 500), $"a shadow: {Count()}");
        Show(new TextStyle(decoration: TextDecoration.underline, decorationColor: Red));
        var thin = Count().Red;
        Check.That(thin > bounds.width, $"a line: {thin}");
        Show(new TextStyle(decoration: TextDecoration.underline, decorationColor: Red, decorationThickness: 3));
        Check.That(Count().Red > 2 * thin, $"a thicker line: {Count().Red} after {thin}");
        Show(new TextStyle());
        Check.Equal((0, 0), Count(), "a plain text again");

        void Show(TextStyle style)
        {
            app.Run(() => parts.value = style);
            app.Settle();
            Check.Equal(bounds, app.Bounds(app.Text("parts")), "the size of the text");
        }
        (int Red, int Blue) Count()
        {
            using var pixels = app.Paint();
            return (CountIn(pixels, bounds, color => color == SKColors.Red), CountIn(pixels, bounds, color => color == SKColors.Blue));
        }
    }

    private static void TextForeground()
    {
        var foreground = new ValueNotifier<Paint>(new Paint { color = Red });
        using var app = App.Material(new Center(child: new ValueListenableBuilder<Paint>(valueListenable: foreground, builder: (_, paint, _) =>
            new Text("III", style: new TextStyle(fontSize: 90, foreground: paint)))));
        var bounds = app.Bounds(app.Text("III"));
        var left = Rect.fromLTRB(bounds.left, bounds.top, bounds.center.dx, bounds.bottom);
        var right = Rect.fromLTRB(bounds.center.dx, bounds.top, bounds.right, bounds.bottom);
        var filled = Count(bounds, SKColors.Red);
        Check.That(filled > 500, $"a color: {filled}");

        Show(new Paint { shader = Doroti.Ui.Gradient.linear(bounds.centerLeft, bounds.centerRight, [Red, Red, Blue, Blue], [0, .5, .5, 1]) });
        Check.That(Count(left, SKColors.Red) > filled / 3 && Count(left, SKColors.Blue) == 0, "a gradient is red on the left");
        Check.That(Count(right, SKColors.Blue) > filled / 3 && Count(right, SKColors.Red) == 0, "a gradient is blue on the right");

        Show(new Paint { color = Red, style = PaintingStyle.stroke, strokeWidth = 2 });
        using (var pixels = app.Paint())
        {
            var middle = Enumerable.Range((int)bounds.left, (int)bounds.width).Select(x => pixels.GetPixel(x, (int)bounds.center.dy).Green < 128).ToArray();
            Check.Equal(6, middle.Zip(middle.Skip(1)).Count(pair => !pair.First && pair.Second), "two walls for each of three letters");
        }
        Show(new Paint { color = Red });
        Check.Equal(filled, Count(bounds, SKColors.Red), "a color again");

        void Show(Paint paint)
        {
            app.Run(() => foreground.value = paint);
            app.Settle();
            Check.Equal(bounds, app.Bounds(app.Text("III")), "the size of the text");
        }
        int Count(Rect area, SKColor expected)
        {
            using var pixels = app.Paint();
            return CountIn(pixels, area, color => color == expected);
        }
    }

    private static void ComposedText()
    {
        var text = new TextEditingController();
        using var app = App.Material(new M.TextField(controller: text,
            style: new TextStyle(fontSize: 60, color: new Color(0xff000000), decorationColor: Blue)));
        var field = app.Bounds(app.One<M.TextField>());
        app.Tap(field.center);
        Check.Equal(0, Type(TextRange.empty), "typed text");
        var part = Type(new TextRange(0, 2));
        var all = Type(new TextRange(0, 4));
        Check.That(part > 0 && all > part * 1.5, $"the composed part is underlined: {part} and {all}");
        Check.Equal(0, Type(TextRange.empty), "committed text");

        int Type(TextRange composing)
        {
            app.Run(() => text.value = new TextEditingValue(text: "nnnn", selection: TextSelection.CreateCollapsed(offset: 4), composing: composing));
            app.Settle();
            using var pixels = app.Paint();
            return CountIn(pixels, field, color => color == SKColors.Blue);
        }
    }

    // The fallback style of MaterialApp. It tells that a Material is missing.
    private static void BareText()
    {
        using var bare = new App(() => new M.MaterialApp(debugShowCheckedModeBanner: false, home: new Center(child: new Text("bare"))));
        var bounds = bare.Bounds(bare.Text("bare"));
        using var pixels = bare.Paint();
        var rows = Enumerable.Range((int)bounds.top, (int)bounds.height).Where(y => IsYellow(pixels.GetPixel((int)bounds.center.dx, y))).ToArray();
        Check.That(rows.Length >= 4 && rows[^1] - rows[0] >= 3, $"two lines: {string.Join(", ", rows)}");
        using var scaffold = App.Material(new Center(child: new Text("bare")));
        using var clean = scaffold.Paint();
        Check.Equal(0, CountIn(clean, Offset.zero & new Size(App.Width, App.Height), IsYellow), "text in a scaffold");

        static bool IsYellow(SKColor color) => color is { Red: > 200, Green: > 200, Blue: < 80 };
    }

    private static int CountIn(SKBitmap pixels, Rect area, Func<SKColor, bool> match)
    {
        var count = 0;
        for (var y = (int)area.top; y < area.bottom && y < pixels.Height; y++)
            for (var x = (int)area.left; x < area.right && x < pixels.Width; x++)
                if (match(pixels.GetPixel(x, y))) count++;
        return count;
    }

    private static void Infinite()
    {
        Check.Equal(Size.infinite, DorotiUiLibrary.Size.lerp(Size.infinite, Size.infinite, 0.5), "size");
        Check.Equal(double.PositiveInfinity, DorotiUiLibrary.lerpDouble(double.PositiveInfinity, double.PositiveInfinity, 0.5), "number");
        Check.Equal(3.0, DorotiUiLibrary.clampDouble(double.NaN, 1, 3), "NaN");
    }

    private static void NaturalHeight()
    {
        TextSpan Span(double? height) => new(text: "high", style: new TextStyle(fontSize: 20, height: height));
        using var app = App.Material(new Column(crossAxisAlignment: CrossAxisAlignment.start, children:
        [
            new RichText(key: new ValueKey<string>("natural"), text: Span(null)),
            new RichText(key: new ValueKey<string>("tall"), text: Span(3)),
            new RichText(key: new ValueKey<string>("reset"), text: new TextSpan(style: new TextStyle(fontSize: 20, height: 3), children: [Span(DorotiUiLibrary.kTextHeightNone)])),
        ]));
        double Height(string key) => app.Bounds(app.All<RichText>().Single(element => Equals(element.widget.key, new ValueKey<string>(key)))).height;
        Check.Near(60, Height("tall"), "three times the font size", 1);
        Check.Near(Height("natural"), Height("reset"), "the height of the font");
    }
}
