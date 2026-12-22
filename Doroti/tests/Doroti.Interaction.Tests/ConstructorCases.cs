using System.Reflection;
using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Gestures;
using Doroti.Framework.Painting;
using Doroti.Framework.Physics;
using Doroti.Framework.Rendering;
using Doroti.Framework.Scheduler;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using C = Doroti.Cupertino;
using M = Doroti.Material;
using Size = Doroti.Ui.Size;
using TextStyle = Doroti.Framework.Painting.TextStyle;

/// <summary>Objects whose constructor left out what the Dart constructor body does.</summary>
internal static class ConstructorCases
{
    internal static readonly (string, Action)[] All =
    [
        ("constructors: a table draws no inner line on its bottom edge", TableLines),
        ("constructors: an image applies its color from the start", ImageColor),
        ("constructors: a paragraph registers with its registrar and scales its text", Paragraph),
        ("constructors: an error box has the text of its message", ErrorBox),
        ("constructors: a platform view takes part in hit testing and gestures", PlatformView),
        ("constructors: Android and UIKit views follow their controller", NativeViews),
        ("constructors: a snapping simulation heads for the nearest size", Snapping),
        ("constructors: a curved animation keeps its curve when it turns around", Curved),
        ("constructors: a train hopping animation listens and hops", TrainHopping),
        ("constructors: friction with constant deceleration stops", Friction),
        ("constructors: a semantics handle calls its listener", SemanticsListener),
        ("constructors: turning semantics on after startup reaches the pipeline", SemanticsSwitch),
        ("constructors: a lifecycle listener listens", Lifecycle),
        ("constructors: a magnifier controller starts hidden", Magnifier),
        ("constructors: the inspector reports a selection change", Inspector),
        ("constructors: a focus node keeps its debug label (Debug only)", FocusLabel),
        ("constructors: the logo with text paints", Logo),
        ("constructors: a live image is dropped with its last listener", LiveImage),
        ("constructors: services have their channels", Channels),
        ("constructors: a tab controller changes its length and its duration", TabControllerCopy),
        ("constructors: a reorderable list builds its items on demand", ReorderableBuilder),
        ("constructors: a scroll driven by a simulation follows it to the end", DrivenBySimulation),
        ("constructors: a polygon is a star without inner corners", Polygon),
        ("constructors: an app with a router needs no builder", RouterApp),
        ("constructors: a spelling toolbar without suggestions is empty", SpellingToolbars),
        ("constructors: a factory hands on the defaults of its target", RedirectedDefaults),
        ("constructors: a raw key event is read from the message of each platform", RawKeyMessages),
    ];

    private static App Empty() => App.Material(new SizedBox());

    // The words in the keys of these messages are also names of locals in the Dart code.
    private static void RawKeyMessages()
    {
        using var app = Empty();
        (string Keymap, string Key, object Value, Type Data)[] messages =
        [
            ("android", "character", "a", typeof(RawKeyEventDataAndroid)),
            ("fuchsia", "codePoint", 97L, typeof(RawKeyEventDataFuchsia)),
            ("macos", "characters", "a", typeof(RawKeyEventDataMacOs)),
            ("ios", "characters", "a", typeof(RawKeyEventDataIos)),
            ("linux", "unicodeScalarValues", 97L, typeof(RawKeyEventDataLinux)),
            ("windows", "characterCodePoint", 97L, typeof(RawKeyEventDataWindows)),
            ("web", "key", "a", typeof(RawKeyEventDataWeb)),
        ];
        foreach (var (keymap, key, value, data) in messages)
        {
            var @event = app.Run(() => RawKeyEvent.CreateFromMessage(new DartMap<string, object?>
            {
                ["keymap"] = keymap, ["type"] = "keydown", ["toolkit"] = "gtk", [key] = value,
            }));
            Check.That(@event is RawKeyDownEvent, $"{keymap}: a key went down");
            Check.Equal(data, @event.data.GetType(), $"{keymap}: data");
            Check.Equal("a", @event.character, $"{keymap}: character");
        }
        string? error = null;
        try { RawKeyEvent.CreateFromMessage(new DartMap<string, object?> { ["keymap"] = "other" }); }
        catch (FlutterError unknown) { error = unknown.ToString(); }
        Check.That(error?.Contains("Unknown keymap for key events: other") == true, $"text of the error: {error}");
    }

    private static void TableLines()
    {
        var border = new RecordingBorder();
        using var app = App.Material(new Table(border: border, children:
            [.. Enumerable.Range(0, 3).Select(i => new TableRow(children: [new SizedBox(height: 10), new SizedBox(height: 10)]))]));
        Check.Sequence([10.0, 20.0], border.Rows!, "lines between the rows");
        Check.Sequence([App.Width / 2], border.Columns!, "lines between the columns");
        App.CheckNoErrors("painting the table");
    }

    private sealed class RecordingBorder : TableBorder
    {
        internal double[]? Rows, Columns;
        public override void paint(Canvas canvas, Rect rect, IEnumerable<double> rows, IEnumerable<double> columns)
        {
            Rows = [.. rows];
            Columns = [.. columns];
        }
    }

    private static void ImageColor()
    {
        using var app = Empty();
        Check.That(Internal.Get(new RenderImage(color: new Color(0xffff0000)), "_colorFilter") is not null, "a color has a filter");
        Check.That(Internal.Get(new RenderImage(), "_colorFilter") is null, "no color has no filter");
    }

    private static void Paragraph()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var registrar = new Registrar();
            var paragraph = new RenderParagraph(new TextSpan(text: "hello"), textDirection: TextDirection.ltr, registrar: registrar);
            Check.Equal(1, registrar.Selectables.Count, "registered selectables");
            Check.Equal(SelectionStatus.none, registrar.Selectables[0].value.status, "status before a selection");
            Check.That(registrar.Selectables[0].value.hasContent, "the text can be selected");
            paragraph.dispose();
            Check.Equal(0, registrar.Selectables.Count, "selectables after disposal");
            Check.Near(20, new RenderParagraph(new TextSpan(text: "a"), textDirection: TextDirection.ltr, textScaleFactor: 2)
                .textScaler.scale(10), "size 10 with a scale factor of 2", 0.001);
            Check.Near(30, new RenderParagraph(new TextSpan(text: "a"), textDirection: TextDirection.ltr,
                textScaler: TextScaler.CreateLinear(3)).textScaler.scale(10), "size 10 with a scaler of 3", 0.001);
        });
    }

    private sealed class Registrar : SelectionRegistrar
    {
        internal List<Selectable> Selectables { get; } = [];
        public void add(Selectable selectable) => Selectables.Add(selectable);
        public void remove(Selectable selectable) => Selectables.Remove(selectable);
    }

    private static void ErrorBox()
    {
        using var app = Empty();
        app.Run(() =>
        {
            Check.That(Internal.Get(new RenderErrorBox("broken"), "_paragraph") is not null, "a message has a paragraph");
            Check.That(Internal.Get(new RenderErrorBox(), "_paragraph") is null, "no message has no paragraph");
        });
        using var broken = App.Material(new LeafError());
        App.CheckNoErrors("painting the error box");
    }

    private sealed class LeafError : LeafRenderObjectWidget
    {
        public override RenderObject createRenderObject(BuildContext context) => new RenderErrorBox("broken");
    }

    private static void PlatformView()
    {
        var controller = new ViewController();
        LongPressGestureRecognizer? longPress = null;
        using var app = App.Material(new SizedBox(width: 200, height: 200, child: new PlatformViewSurface(controller: controller,
            hitTestBehavior: PlatformViewHitTestBehavior.opaque, gestureRecognizers:
            [
                new Factory<OneSequenceGestureRecognizer>(() => new EagerGestureRecognizer()),
            ])));
        App.CheckNoErrors("showing the view");
        app.Drag(new Offset(50, 50), new Offset(20, 0), steps: 2);
        Check.That(controller.Events >= 4, $"the view receives the pointer, got {controller.Events} events");
        App.CheckNoErrors("touching the view");
        app.Run(() =>
        {
            // A recognizer without a callback does not compete, so it is given one.
            var render = new PlatformViewRenderBox(controller, PlatformViewHitTestBehavior.opaque,
                [new Factory<OneSequenceGestureRecognizer>(() => longPress = new LongPressGestureRecognizer())]);
            Check.That(longPress?.onLongPress is not null, "a long press recognizer competes");
            Check.That(longPress!.team is { captain: not null }, "the view leads the team of its recognizers");
            render.dispose();
        });
    }

    private sealed class ViewController : PlatformViewController
    {
        internal int Events;
        public override long viewId => 7;
        public override Future dispatchPointerEvent(Doroti.Ui.PointerEvent @event)
        {
            Events++;
            return Future<object?>.value(null);
        }
        public override Future dispose() => Future<object?>.value(null);
        public override Future clearFocus() => Future<object?>.value(null);
    }

    private static void NativeViews()
    {
        using var app = Empty();
        app.Run(() =>
        {
            HashSet<Factory<OneSequenceGestureRecognizer>> eager = [new(() => new EagerGestureRecognizer())];
            var android = PlatformViewsService.initAndroidView(8, "view", TextDirection.ltr);
            var view = new RenderAndroidView(android, PlatformViewHitTestBehavior.opaque, eager);
            var created = (List<Action<long>>)Internal.Get(android, "_platformViewCreatedCallbacks")!;
            Check.Equal(1, created.Count, "creation listeners of the Android view");
            Check.That(view.hitTestSelf(Offset.zero), "the Android view is hit");
            view.dispose();
            Check.Equal(0, created.Count, "creation listeners after disposal");
            var uiKit = new RenderUiKitView(new UiKitViewController(9, TextDirection.ltr), PlatformViewHitTestBehavior.opaque, eager);
            Check.That(Internal.Get(uiKit, "_gestureRecognizer") is not null, "the UIKit view recognizes gestures");
            uiKit.dispose();
        });
    }

    private static void Snapping()
    {
        Simulation Create(double position, double velocity, Duration? duration = null) => (Simulation)Internal.New(
            typeof(DraggableScrollableSheet), "_SnappingSimulation__draggable_scrollable_sheet",
            position, velocity, new List<double> { 100, 300, 600 }, duration, null);
        var near = Create(position: 280, velocity: 0);
        Check.Near(1600, near.dx(0), "speed towards the size above", 0.001);
        Check.Near(300, near.x(1), "end", 0.001);
        Check.That(near.isDone(1) && !near.isDone(0.001), "it ends at the size");
        Check.Near(100, Create(position: 280, velocity: -2000).x(1), "end of a fling down", 0.001);
        Check.Near(-2000, Create(position: 280, velocity: -2000).dx(0), "speed of a fling down", 0.001);
        Check.Near(200, Create(position: 280, velocity: 0, duration: Duration.Create(milliseconds: 100)).dx(0),
            "speed for 20 pixels in 100 ms", 0.001);
    }

    private static void Curved()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var parent = new AnimationController(duration: Duration.Create(seconds: 1), vsync: new Vsync());
            var curved = new CurvedAnimation(parent: parent, curve: Curves.easeIn, reverseCurve: Curves.easeOut);
            parent.forward(from: 0.0);
            parent.value = 0.5;
            parent.forward(from: 0.5);
            var before = curved.value;
            parent.reverse();
            Check.Near(before, curved.value, "value when it turns around in the middle", 0.001);
            curved.dispose();
            parent.dispose();
        });
    }

    internal sealed class Vsync : TickerProvider
    {
        public Ticker createTicker(Action<Duration> onTick) => new(onTick);
    }

    private static void TrainHopping()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var current = new AnimationController(value: 0.8, vsync: new Vsync());
            var next = new AnimationController(value: 0.2, vsync: new Vsync());
            int notified = 0, switched = 0;
            var hopping = new TrainHoppingAnimation(current, next, onSwitchedTrain: () => switched++);
            hopping.addListener(() => notified++);
            current.value = 0.7;
            Check.Equal(1, notified, "notifications after the first train moved");
            next.value = 0.75;
            Check.Equal(1, switched, "switches after the second train passed the first");
            Check.That(ReferenceEquals(next, hopping.currentTrain), "the second train drives");
            hopping.dispose();
            var same = new TrainHoppingAnimation(current, next = new AnimationController(value: 0.7, vsync: new Vsync()));
            Check.That(ReferenceEquals(next, same.currentTrain), "trains with one value use the second");
        });
    }

    private static void Friction()
    {
        var plain = new FrictionSimulation(0.135, 0, 1000);
        Check.Near(1000 / 2.0, plain.finalX, "end without deceleration", 1);
        var braked = new FrictionSimulation(0.135, 0, 1000, constantDeceleration: 500);
        var end = braked.finalX;
        Check.That(end > 0 && end < plain.finalX, $"deceleration shortens the way, got {end}");
        Check.Near(end, braked.x(10), "position long after the end", 0.001);
        Check.Near(0, braked.dx(10), "speed long after the end", 0.001);
        Check.That(braked.isDone(10), "it is done");
    }

    private static void SemanticsListener()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var owner = new PipelineOwner(onSemanticsUpdate: _ => { });
            var called = 0;
            var handle = owner.ensureSemantics(() => called++);
            owner.semanticsOwner!.notifyListeners();
            Check.Equal(1, called, "calls");
            handle.dispose();
            owner.dispose();
        });
    }

    private static void SemanticsSwitch()
    {
        using var app = Empty();
        SemanticsOwnerState(false, "at startup");
        var handle = app.Run(() => ((WidgetsFlutterBinding)WidgetsBinding.instance).ensureSemantics());
        app.Settle();
        SemanticsOwnerState(true, "once semantics are on");
        app.Run(handle.dispose);
        app.Settle();
        SemanticsOwnerState(false, "once semantics are off again");
        // A view that could show semantics turns them on by itself, so this one cannot, and says so.
        App.ForgetErrors("'accessibility.semantics' is unavailable");
        App.CheckNoErrors("switching semantics");

        void SemanticsOwnerState(bool expected, string when) => app.Run(() =>
            Check.Equal(expected, WidgetsBinding.instance.renderViews.Single().owner!.semanticsOwner is not null, $"semantics owner {when}"));
    }

    private static void Lifecycle()
    {
        using var app = Empty();
        var states = new List<AppLifecycleState>();
        app.Run(() =>
        {
            var listener = new AppLifecycleListener(onStateChange: states.Add);
            WidgetsBinding.instance.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
            WidgetsBinding.instance.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
            listener.dispose();
            WidgetsBinding.instance.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
            WidgetsBinding.instance.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
        });
        Check.Sequence([AppLifecycleState.inactive, AppLifecycleState.resumed], states, "states until disposal");
    }

    private static void Magnifier()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var animation = new AnimationController(value: 1, vsync: new Vsync());
            _ = new MagnifierController(animationController: animation);
            Check.Near(0, animation.value, "animation value", 0);
        });
    }

    private static void Inspector()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var inspector = WidgetInspectorService.instance;
            var calls = 0;
            inspector.selectionChangedCallback = () => calls++;
            try
            {
                inspector.selection.currentElement = app.One<Doroti.Material.Scaffold>();
                Check.Equal(1, calls, "calls");
            }
            finally
            {
                inspector.selectionChangedCallback = null;
                inspector.selection.clear();
            }
        });
    }

    private static void FocusLabel()
    {
#if DEBUG
        const string? expected = "label";
#else
        const string? expected = null;
#endif
        Check.Equal(expected, new FocusNode(debugLabel: "label").debugLabel, "label");
    }

    private static void Logo()
    {
        using var app = Empty();
        foreach (var style in Enum.GetValues<FlutterLogoStyle>())
        {
            var recorder = new PictureRecorder();
            var canvas = new Canvas(recorder);
            app.Run(() =>
            {
                var painter = new FlutterLogoDecoration(style: style).createBoxPainter(() => { });
                painter.paint(canvas, Offset.zero, new ImageConfiguration(size: new Size(300, 100)));
                painter.dispose();
            });
        }
    }

    private sealed class Completer : ImageStreamCompleter;

    private static ImageStreamListener Listener() => new((_, _) => { });

    private static void LiveImage()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var completer = new Completer();
            var removed = 0;
            var listener = Listener();
            completer.addListener(listener);
            Internal.New(typeof(ImageCache), "_LiveImage__image_cache", completer, (Action)(() => removed++));
            completer.removeListener(listener);
            Check.Equal(1, removed, "removals");
        });
    }

    private static void Channels()
    {
        using var app = Empty();
        app.Run(() =>
        {
            var answered = false;
            var update = new StandardMethodCodec().encodeMethodCall(new MethodCall("push",
                new DartMap<object?, object?> { ["enabled"] = true }));
            ((WidgetsFlutterBinding)WidgetsBinding.instance).defaultBinaryMessenger.handlePlatformMessage("flutter/restoration", update,
                _ => answered = true);
            app.Pump(2);
            Check.That(answered, "restoration data from the host is received");
            Check.That(new SensitiveContentService().sensitiveContentChannel is not null, "sensitive content channel");
            Check.That(new DefaultSpellCheckService().spellCheckChannel is not null, "spell check channel");
        });
    }

    // The constructors below have a name in Dart. They once ran the unnamed constructor first, with
    // blank arguments that it does not take.

    private static void TabControllerCopy()
    {
        var length = new ValueNotifier<int>(4);
        M.TabController Controller(App app) => app.Run(() => M.DefaultTabController.of(app.One<SizedBox>()));
        using var app = App.Material(new ValueListenableBuilder<int>(valueListenable: length, builder: (_, value, _) =>
            new M.DefaultTabController(length: value, initialIndex: value - 1, animationDuration: Duration.Create(milliseconds: 100 * value),
                child: new SizedBox())));
        app.Run(() => length.value = 2);
        app.Settle();
        App.CheckNoErrors("a shorter controller");
        Check.Equal(2L, Controller(app).length, "length");
        Check.Equal(1L, Controller(app).index, "the last tab is selected");
        Check.Equal(200L, Controller(app).animationDuration.inMilliseconds, "duration");
        app.Run(() => Controller(app).animateTo(0));
        app.Settle();
        Check.Equal(0.0, Controller(app).animation!.value, "it still moves");
    }

    private static void ReorderableBuilder()
    {
        using var app = App.Material(M.ReorderableListView.CreateBuilder(itemCount: 3, onReorderItem: (_, _) => { },
            itemBuilder: (_, index) => new SizedBox(key: new ValueKey<long>(index), height: 40, child: new Text($"item {index}"))));
        App.CheckNoErrors("a list built on demand");
        Check.Sequence(["item 0", "item 1", "item 2"], app.All<Text>().Select(element => ((Text)element.widget).data), "items");
    }

    private static void DrivenBySimulation()
    {
        var controller = new ScrollController();
        using var app = App.Material(new SingleChildScrollView(controller: controller, child: new SizedBox(height: 5000)));
        var position = (ScrollPositionWithSingleContext)controller.position;
        app.Run(() => position.beginActivity(DrivenScrollActivity.CreateSimulation(position,
            new FrictionSimulation(0.135, 0, 1000), position.context.vsync)));
        app.Pump(10);
        Check.That(controller.offset is > 50 and < 300, $"after ten frames: {controller.offset}");
        app.Settle();
        Check.Near(1000 / -Math.Log(0.135), controller.offset, "the end of the simulation", 5);
    }

    private static void Polygon()
    {
        var polygon = StarBorder.CreatePolygon(sides: 6, pointRounding: 0.25, rotation: 30, squash: 0.5);
        Check.Equal((6.0, 0.25, 0.0, 0.5), (polygon.points, polygon.pointRounding, polygon.valleyRounding, polygon.squash), "shape");
        Check.Near(30, polygon.rotation, "rotation", 1e-9);
        Check.Near(Math.Cos(Math.PI / 6), polygon.innerRadiusRatio, "the inner radius of a hexagon", 1e-9);
    }

    private static void RouterApp()
    {
        using var app = new App(() => WidgetsApp.CreateRouter(color: new Color(0xffffffff), routerDelegate: new OnePage()));
        App.CheckNoErrors("starting");
        app.Text("the page");
    }

    private sealed class OnePage : RouterDelegate<object>
    {
        public override void addListener(Action listener) { }
        public override void removeListener(Action listener) { }
        public override Widget build(BuildContext context) => new Text("the page");
        public override Future<bool> popRoute() => Future<bool>.value(false);
        public override Future setNewRoutePath(object configuration) => Future.value();
    }

    private static void SpellingToolbars()
    {
        using var app = App.Material(new M.TextField());
        var state = (EditableTextState)((StatefulElement)app.One<EditableText>()).state;
        app.Run(() =>
        {
            Check.Equal(0, M.SpellCheckSuggestionsToolbar.CreateEditableText(editableTextState: state).buttonItems.Count, "Material");
            Check.Equal(0, C.CupertinoSpellCheckSuggestionsToolbar.CreateEditableText(editableTextState: state).buttonItems.Count, "Cupertino");
        });
    }

    private static void RedirectedDefaults()
    {
        Check.Equal(1.0, NetworkImage.Create("https://example.com/a.png").scale, "scale of a network image");
        using var app = App.Material(new SizedBox());
        app.Run(() =>
        {
            Check.That(Focus.CreateWithExternalFocusNode(child: new SizedBox(), focusNode: new FocusNode()).includeSemantics, "focus semantics");
            Check.That(FocusScope.CreateWithExternalFocusNode(child: new SizedBox(), focusScopeNode: new FocusScopeNode()).includeSemantics,
                "focus scope semantics");
        });
        var dialog = M.AlertDialog.CreateAdaptive();
        Check.Equal(Duration.Create(milliseconds: 100),
            (Duration)dialog.GetType().GetProperty("insetAnimationDuration")!.GetValue(dialog)!, "inset animation of a dialog");
        Check.Equal("WidgetStateMouseCursor()", WidgetStateMouseCursor.CreateResolveWith(_ => SystemMouseCursors.basic).debugDescription,
            "a cursor's description");
    }
}
