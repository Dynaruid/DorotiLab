using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Semantics;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using M = Doroti.Material;
using Size = Doroti.Ui.Size;
using TextStyle = Doroti.Framework.Painting.TextStyle;

/// <summary>
/// Values that Dart leaves out or sets to null: an optional argument must not be asked for, and a null
/// must not become the default of a C# value type.
/// </summary>
internal static class ArgumentCases
{
    internal static readonly (string, Action)[] All =
    [
        ("arguments: a centered widget needs no text direction", Center),
        ("arguments: boxes that align their child need no text direction", AligningBoxes),
        ("arguments: a native view takes the text direction of its place", NativeViews),
        ("arguments: scroll metrics can be unknown", Metrics),
        ("arguments: a tween can start without one of its ends", Tweens),
        ("arguments: an about dialog opens", AboutDialog),
        ("arguments: semantics describe themselves", SemanticsTree),
        ("arguments: an error made of parts has a message", ErrorMessage),
        ("arguments: a platform message without an answer is no error", PlatformMessage),
        ("arguments: only some platforms name the route after the app bar", RouteName),
        ("arguments: a theme without a clip has none", ThemeClips),
        ("arguments: what is unknown stays unknown", Unknown),
        ("arguments: equal values are equal", EqualValues),
        ("arguments: a builder of numbers has no data before the first one", AsyncNumbers),
    ];

    private static void AsyncNumbers()
    {
        AsyncSnapshot<int>? snapshot = null;
        string Shown() => snapshot!.hasError ? "error" : snapshot.hasData ? $"{snapshot.data}" : "nothing";
        Widget Build(BuildContext context, AsyncSnapshot<int> current)
        {
            snapshot = current;
            return new SizedBox();
        }

        Completer<int> number = new(), failure = new();
        var stream = new StreamController<int>();
        var shown = new ValueNotifier<Widget>(new FutureBuilder<int>(future: number.future, builder: Build));
        using var app = App.Material(new ValueListenableBuilder<Widget>(valueListenable: shown, builder: (_, widget, _) => widget));
        void Show(Widget widget)
        {
            app.Run(() => shown.value = widget);
            app.Pump();
        }

        Check.Equal("nothing", Shown(), "a future that has not completed");
        app.Run(() => number.complete(0));
        app.Wait(50);
        Check.Equal("0", Shown(), "a future that completed with 0");

        Show(new FutureBuilder<int>(key: new ValueKey<string>("failure"), future: failure.future, builder: Build));
        app.Run(() => failure.completeError(new InvalidOperationException("no number")));
        app.Wait(50);
        Check.Equal("error", Shown(), "a future that failed");

        Show(new StreamBuilder<int>(stream: stream.stream, builder: Build));
        Check.Equal("nothing", Shown(), "a stream without an event");
        app.Run(() => stream.add(0));
        app.Wait(50);
        Check.Equal("0", Shown(), "a stream with an event");

        Show(new FutureBuilder<int>(key: new ValueKey<string>("initial"), initialData: 0, builder: Build));
        Check.Equal("0", Shown(), "an initial 0 of a future builder");
        Show(new StreamBuilder<int>(key: new ValueKey<string>("initial"), initialData: 0, builder: Build));
        Check.Equal("0", Shown(), "an initial 0 of a stream builder");
        App.CheckNoErrors("building");
    }

    private static void EqualValues()
    {
        static TextEditingValue Composing() => new(text: "\ud55c", selection: TextSelection.CreateCollapsed(offset: 1), composing: new TextRange(start: 0, end: 1));
        Check.That(Composing().Equals(Composing()) && Composing().GetHashCode() == Composing().GetHashCode(), "text that is being composed");
        static TextStyle Shaded(double blur) => new(shadows: [new Shadow(new Color(0xff000000), new Offset(1, 2), blur)]);
        Check.That(Shaded(3).Equals(Shaded(3)) && !Shaded(3).Equals(Shaded(4)), "a text style with a shadow");
        Check.Equal(RenderComparison.identical, Shaded(3).compareTo(Shaded(3)), "difference of two equal styles");
    }

    private static void Center()
    {
        using var app = new App(() => new Center(child: new SizedBox(width: 10, height: 20)));
        App.CheckNoErrors("building");
        Check.Equal(new Offset(400, 300), app.Bounds(app.One<SizedBox>()).center, "center");
    }

    private static void AligningBoxes()
    {
        using var app = App.Material(new SizedBox());
        app.Run(() =>
        {
            RenderBox[] boxes =
            [
                new RenderPositionedBox(alignment: Alignment.topLeft),
                new RenderConstrainedOverflowBox(alignment: Alignment.topLeft),
                new RenderSizedOverflowBox(requestedSize: new Size(10, 10), alignment: Alignment.topLeft),
                new RenderFractionallySizedOverflowBox(alignment: Alignment.topLeft),
                new RenderConstraintsTransformBox(alignment: Alignment.topLeft, textDirection: null, constraintsTransform: constraints => constraints),
            ];
            foreach (var box in boxes) Check.That(((RenderAligningShiftedBox)box).textDirection is null, box.GetType().Name);
        });
    }

    private static void NativeViews()
    {
        Check.That(new UiKitView(viewType: "map").layoutDirection is null, "iOS");
        Check.That(new AppKitView(viewType: "map").layoutDirection is null, "macOS");
    }

    private static void Metrics()
    {
        foreach (var metrics in new FixedScrollMetrics[]
        {
            new PageMetrics(null, null, null, null, AxisDirection.right, 1, 1),
            new FixedExtentMetrics(null, null, null, null, AxisDirection.down, 0, 1),
        })
            Check.That(!metrics.hasPixels && !metrics.hasContentDimensions && !metrics.hasViewportDimension, metrics.GetType().Name);
    }

    private static void Tweens()
    {
        Check.Equal(5L, new IntTween(end: 10).transform(0.5), "whole numbers");
        Check.Equal(5L, new StepTween(end: 10).transform(0.59), "steps");
        Check.Equal(new Offset(10, 20), new M.MaterialPointArcTween(end: new Offset(10, 20)).transform(1), "point on an arc");
        Check.That(new M.MaterialRectCenterArcTween(begin: Rect.fromLTWH(0, 0, 10, 10)).centerArc is null, "no arc without an end");
        Check.That(new M.MaterialRectArcTween(end: Rect.fromLTWH(0, 0, 10, 10)).begin is null, "no start");
    }

    private static void AboutDialog()
    {
        BuildContext? context = null;
        using var app = App.Material(new Builder(builder: inner => { context = inner; return new SizedBox(); }));
        app.Run(() => M.AboutLibrary.showAboutDialog(context!, applicationName: "Doroti Lab"));
        app.Settle();
        App.CheckNoErrors("opening the dialog");
        app.Text("Doroti Lab");
    }

    private static void SemanticsTree()
    {
        using var app = App.Material(new SizedBox());
        app.Run(() =>
        {
            var node = new SemanticsNode();
            node.updateWith(new SemanticsConfiguration { label = "outer", textDirection = TextDirection.ltr },
                [new SemanticsNode { rect = Rect.fromLTWH(0, 0, 10, 10) }]);
            var text = node.toDiagnosticsNode(name: "node", style: null).toStringDeep();
            Check.That(text.Contains("SemanticsNode") && text.Contains("outer"), text);
        });
    }

    private static void ErrorMessage() => Check.Equal("what happened\nwhy it happened",
        new FlutterError([new ErrorSummary("what happened"), new ErrorDescription("why it happened")]).Message, "message");

    private static void PlatformMessage()
    {
        using var app = App.Material(new SizedBox());
        var seen = new List<bool>();
        Exception? failure = null;
        app.Run(() => DartRuntimePrimitives.Ignore(Send()));
        app.Settle();
        Check.Sequence([true], seen, "calls");
        Check.That(failure is null, $"answering: {failure?.Message}");

        async Future Send()
        {
            ServicesBinding.instance.setSystemUiChangeCallback(async visible => { seen.Add(visible); await Task.CompletedTask; });
            try
            {
                await (Future<object>)Internal.Invoke(ServicesBinding.instance, "_handlePlatformMessage",
                    new MethodCall("SystemChrome.systemUIChange", new List<object> { true }))!;
            }
            catch (Exception error)
            {
                failure = error;
            }
        }
    }

    private static void RouteName()
    {
        foreach (var (system, expected) in new (HostOperatingSystem, bool?)[] { (HostOperatingSystem.iOS, null), (HostOperatingSystem.android, true) })
        {
            using var app = new App(() => new M.MaterialApp(debugShowCheckedModeBanner: false,
                home: new M.Scaffold(appBar: new M.AppBar(title: new Text("title")))), system);
            var title = app.All<Semantics>(app.One<M.AppBar>()).Select(element => (Semantics)element.widget)
                .Single(widget => widget.properties.header == true);
            Check.Equal(expected, title.properties.namesRoute, $"the title names the route on {system}");
        }
    }

    private static void ThemeClips()
    {
        Check.Equal(null, new M.CardTheme(child: new SizedBox()).clipBehavior, "card");
        Check.Equal(null, new M.DialogTheme(child: new SizedBox()).clipBehavior, "dialog");
        Check.Equal(null, new ScrollableDetails(AxisDirection.down).clipBehavior, "scrollable");
    }

    private static void Unknown()
    {
        using var app = App.Material(new M.TextField());
        App.CheckNoErrors("building");
        app.Run(() =>
        {
            Check.Equal(null, MediaQuery.maybePlatformBrightnessOf(WidgetsBinding.instance.rootElement!), "brightness above every view");
            Check.Equal(null, ((WidgetsFlutterBinding)WidgetsBinding.instance).getRectOfSemanticsNodeInViewCoordinates(1, 1), "place of a node");
            var decorator = (StatefulElement)app.One<M.InputDecorator>();
            foreach (var config in new[] { "_SwitchConfigCupertino__switch", "_SwitchConfigM3__switch" })
                Check.Equal(null, (double?)Internal.Get(Internal.New(typeof(M.Switch), config, decorator), "thumbOffset"), $"thumb offset of {config}");
        });
    }
}
