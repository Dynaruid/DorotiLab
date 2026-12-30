using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Gestures;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using C = Doroti.Cupertino;
using M = Doroti.Material;
using Size = Doroti.Ui.Size;
using TextStyle = Doroti.Framework.Painting.TextStyle;

/// <summary>Widgets that need what their parts' constructors left out, driven by input.</summary>
internal static class WidgetCases
{
    internal static readonly (string, Action)[] All =
    [
        ("widgets: an inherited notifier rebuilds its dependents", InheritedNotifier),
        ("widgets: a nested scroll view scrolls its header, then its body", NestedScroll),
        ("widgets: a nested scroll view starts at its controller's offset", NestedInitialOffset),
        ("widgets: a nested scroll view restores the offset of its body", NestedRestore),
        ("widgets: dragging a list item reorders the list", Reorder),
        ("widgets: a draggable sheet snaps", Sheet),
        ("widgets: a hero flight ends", HeroFlight),
        ("widgets: a selection listener sees the selection", SelectionListening),
        ("widgets: sliver semantics reach the render object", SliverLabel),
        ("widgets: a long press starts a drag", LongPressDrag),
        ("widgets: a double tap is recognized", DoubleTap),
        ("widgets: a multi tap recognizer sees taps and long taps", MultiTap),
        ("widgets: each contact has its own pointer number", PointerNumbers),
        ("widgets: a Material page moves in and out", MaterialPage),
        ("widgets: a Cupertino menu item can be built and chosen", CupertinoMenu),
        ("widgets: a Cupertino menu opens again after it has closed", CupertinoMenuReopen),
        ("widgets: a disabled radio button is painted as disabled", RadioStates),
        ("widgets: a Cupertino radio button has its own border colors", CupertinoRadioBorder),
        ("widgets: a sliding segmented control has its own corners", SlidingControlCorners),
        ("widgets: a drawer closes when it is flung at its own speed", DrawerFling),
        ("widgets: an open context menu follows a drag within its own padding", ContextMenuDrag),
        ("widgets: only the primary button makes a double tap", DoubleTapButton),
        ("widgets: a text field of one line drops line breaks and keeps its formatters", SingleLine),
        ("widgets: arrow keys choose an option of an autocomplete field", AutocompleteKeys),
        ("widgets: a wheel animates to an item", WheelAnimation),
        ("widgets: a looping wheel turns past its first item", LoopingWheel),
        ("widgets: a resizing header shrinks to its smallest size", ResizingHeader),
        ("widgets: a widget in a text has a place and a size", WidgetInText),
        ("widgets: a widget in an editable text has a place and a size", WidgetInEditableText),
        ("widgets: an animated icon can be tapped", AnimatedIconTap),
        ("widgets: the last week of a month is in the range picker", RangePickerWeeks),
        ("widgets: the inspector shows its exit button", InspectorButton),
        ("widgets: a focus node with children moves to another scope", FocusMove),
        ("widgets: a submenu opens", Submenu),
        ("widgets: an app closes while a text field has the focus", CloseFocused),
        ("widgets: microtasks wait until a closing app is unmounted", CloseMicrotasks),
    ];

    private sealed class Counter(ValueNotifier<long> notifier, Widget child)
        : InheritedNotifier<ValueNotifier<long>>(notifier: notifier, child: child)
    {
        internal static long Of(BuildContext context) =>
            context.dependOnInheritedWidgetOfExactType<Counter>()!.notifier!.value;
    }

    private static void InheritedNotifier()
    {
        var counter = new ValueNotifier<long>(1);
        var seen = new List<long>();
        using var app = App.Material(new Counter(counter, new Builder(builder: context =>
        {
            seen.Add(Counter.Of(context));
            return new SizedBox();
        })));
        app.Run(() => counter.value = 2);
        app.Settle();
        app.Run(() => counter.value = 3);
        app.Settle();
        Check.Sequence([1L, 2L, 3L], seen, "values built");
        App.CheckNoErrors("notifying");
    }

    private static NestedScrollView Nested(GlobalKey<NestedScrollViewState> key, Widget body, ScrollController? controller = null) =>
        new(key: key, controller: controller, headerSliverBuilder: (_, _) =>
            [new SliverToBoxAdapter(child: new SizedBox(height: 200, child: new Text("header")))], body: body);

    private static ListView Rows(string name, Key? key = null) => new(key: key, children:
        [.. Enumerable.Range(0, 50).Select(i => new SizedBox(height: 50, child: new Text($"{name} {i}")))]);

    private static void NestedScroll()
    {
        var key = GlobalKey<NestedScrollViewState>.Create();
        using var app = App.Material(Nested(key, Rows("row")));
        App.CheckNoErrors("building the view");
        var center = new Offset(400, 400);
        double Outer() => app.State(key).outerController.offset;
        double Inner() => app.State(key).innerController.offset;
        app.Drag(center, new Offset(0, -118), hold: 10);
        app.Settle();
        Check.That(Outer() is > 80 and < 200 && Inner() == 0, $"a short drag moves only the header: {Outer()}, {Inner()}");
        app.Drag(center, new Offset(0, -300), hold: 10);
        app.Settle();
        Check.Near(200, Outer(), "header offset once it is scrolled away", 0.001);
        Check.That(Inner() > 100, $"the rest moves the body: {Inner()}");
        app.Drag(new Offset(400, 100), new Offset(0, 450), hold: 10);
        app.Settle();
        Check.That(Inner() == 0 && Outer() < 200, $"dragging back returns the body first: {Outer()}, {Inner()}");
        // A fling runs through the ballistic simulation of both.
        app.Drag(center, new Offset(0, -300), steps: 4);
        app.Settle();
        Check.Near(200, Outer(), "header offset after a fling", 0.001);
        Check.That(Inner() > 200, $"a fling reaches the body: {Inner()}");
        App.CheckNoErrors("scrolling");
    }

    private static void NestedInitialOffset()
    {
        var key = GlobalKey<NestedScrollViewState>.Create();
        using var app = App.Material(Nested(key, Rows("row"), new ScrollController(initialScrollOffset: 120)));
        Check.Near(120, app.State(key).outerController.offset, "header offset", 0.001);
        Check.Near(0, app.State(key).innerController.offset, "body offset", 0.001);
        App.CheckNoErrors("building the view");
    }

    private static void NestedRestore()
    {
        var key = GlobalKey<NestedScrollViewState>.Create();
        var page = new ValueNotifier<string>("a");
        using var app = App.Material(Nested(key, new ValueListenableBuilder<string>(valueListenable: page,
            builder: (_, value, _) => Rows(value, new PageStorageKey<string>(value)))));
        double Inner() => app.State(key).innerController.offset;
        app.Drag(new Offset(400, 500), new Offset(0, -450), hold: 10);
        app.Settle();
        var offset = Inner();
        Check.That(offset > 100, $"the body scrolled: {offset}");
        app.Run(() => page.value = "b");
        app.Settle();
        Check.Near(0, Inner(), "offset of a page not seen before", 0.001);
        app.Run(() => page.value = "a");
        app.Settle();
        Check.Near(offset, Inner(), "offset of the first page", 0.001);
        App.CheckNoErrors("switching pages");
    }

    private static void Reorder()
    {
        var moves = new List<(long, long)>();
        using var app = App.Material(new M.ReorderableListView(buildDefaultDragHandles: false,
            onReorder: (from, to) => moves.Add((from, to)), children:
            [.. Enumerable.Range(0, 5).Select(i => new ReorderableDragStartListener(key: new ValueKey<int>(i), index: i,
                child: new SizedBox(height: 50, child: new Text($"row {i}"))))]));
        App.CheckNoErrors("building the list");
        app.Down(new Offset(100, 25));
        for (var i = 1; i <= 20; i++) app.Move(new Offset(100, 25 + i * 5.5));
        App.CheckNoErrors("dragging");
        // The dragged row is drawn in the overlay, under the pointer.
        Check.Near(110, app.Bounds(app.Text("row 0")).top, "top of the dragged row", 1);
        app.Up(new Offset(100, 135));
        app.Settle();
        Check.Sequence([(0L, 3L)], moves, "moves");
        App.CheckNoErrors("dropping");
    }

    private static void Sheet()
    {
        foreach (var duration in new Duration?[] { null, Duration.Create(milliseconds: 100) })
        {
            var controller = new DraggableScrollableController();
            using var app = App.Material(new DraggableScrollableSheet(controller: controller, initialChildSize: 0.3,
                minChildSize: 0.2, maxChildSize: 0.9, snap: true, snapSizes: [0.5], snapAnimationDuration: duration,
                builder: (_, scroll) => new ListView(controller: scroll,
                    children: [.. Enumerable.Range(0, 50).Select(i => new SizedBox(height: 50, child: new Text($"row {i}")))])));
            var start = new Offset(400, 500);
            app.Drag(start, new Offset(0, -100), hold: 10);
            app.Settle();
            Check.Near(0.5, controller.size, "size after a slow drag", 0.001);
            app.Drag(start, new Offset(0, -100), steps: 4);
            app.Settle();
            Check.Near(0.9, controller.size, "size after a fling up", 0.001);
            App.CheckNoErrors("snapping");
        }
    }

    private sealed class Flyer : StatelessWidget
    {
        public override Widget build(BuildContext context) => new SizedBox(width: 50, height: 50);
    }

    private sealed class Destination : StatelessWidget
    {
        public override Widget build(BuildContext context) => new Align(alignment: Alignment.bottomRight,
            child: new Hero(tag: "hero", child: new Flyer()));
    }

    private static void HeroFlight()
    {
        using var app = App.Material(new Align(alignment: Alignment.topLeft, child: new Hero(tag: "hero", child: new Flyer())));
        app.Run(() => Navigator.of(app.One<Hero>()).push(new PageRouteBuilder<object>(pageBuilder: (_, _, _) => new Destination())));
        app.Pump(8);
        Check.Equal(0, app.All<Flyer>(app.One<Destination>()).Count(), "the destination is empty during the flight");
        app.Settle();
        Check.Equal(1, app.All<Flyer>(app.One<Destination>()).Count(), "the destination has the hero after the flight");
        Check.Near(App.Width - 50, app.Bounds(app.One<Flyer>(app.One<Destination>())).left, "left edge after the flight");
        app.Run(() => Navigator.of(app.One<Destination>()).pop<object>());
        app.Settle();
        Check.Equal(1, app.All<Flyer>().Count(), "heroes after the way back");
        Check.Near(0, app.Bounds(app.One<Flyer>()).left, "left edge after the way back");
        App.CheckNoErrors("flying");
    }

    private static void SelectionListening()
    {
        var notifier = new SelectionListenerNotifier();
        using var app = App.Material(new M.SelectionArea(child: new SelectionListener(selectionNotifier: notifier,
            child: new Text("hello world"))));
        Check.That(notifier.registered, "the notifier has its selection");
        // Each container registers with the next one after a frame, and there are three.
        app.Run(() => Doroti.Framework.Scheduler.SchedulerBinding.instance.scheduleFrame());
        app.Settle();
        var changes = 0;
        app.Run(() => notifier.addListener(() => changes++));
        app.Run(() => Actions.invoke(app.Text("hello world"), new SelectAllTextIntent(SelectionChangedCause.keyboard)));
        app.Settle();
        Check.That(changes > 0, "the notifier reports a change");
        Check.Equal(SelectionStatus.uncollapsed, notifier.selection.status, "status");
        Check.Equal((0L, 11L), (notifier.selection.range!.startOffset, notifier.selection.range.endOffset), "range");
        App.CheckNoErrors("selecting");
    }

    private static void SliverLabel()
    {
        using var app = App.Material(new CustomScrollView(slivers: [new SliverSemantics(label: "group", container: true,
            sliver: new SliverToBoxAdapter(child: new SizedBox(height: 10)))]));
        App.CheckNoErrors("building the sliver");
        var render = (RenderSliverSemanticsAnnotations)app.Run(() => app.One<SliverSemantics>().findRenderObject()!);
        Check.Equal("group", render.properties.label, "label");
        Check.That(render.container, "container");
    }

    private static void LongPressDrag()
    {
        var log = new List<string>();
        using var app = App.Material(new Align(alignment: Alignment.topLeft, child: new LongPressDraggable<string>(data: "data",
            onDragStarted: () => log.Add("started"), onDraggableCanceled: (_, _) => log.Add("canceled"),
            feedback: new SizedBox(width: 50, height: 50, child: new Text("feedback")),
            child: new ColoredBox(color: new Color(0xff00ff00), child: new SizedBox(width: 50, height: 50)))));
        App.CheckNoErrors("building the draggable");
        var at = new Offset(25, 25);
        app.Drag(at, new Offset(0, 100));
        Check.Sequence([], log, "callbacks after a drag without a long press");
        app.Down(at);
        app.Wait(650);
        Check.Sequence(["started"], log, "callbacks after a long press");
        app.Move(at + new Offset(100, 100));
        app.Pump(2);
        Check.Near(100, app.Bounds(app.Text("feedback")).left, "left edge of the feedback", 1);
        app.Up(at + new Offset(100, 100));
        app.Settle();
        Check.Sequence(["started", "canceled"], log, "callbacks after the drop");
        App.CheckNoErrors("dragging");
    }

    private static void DoubleTap()
    {
        int taps = 0, doubleTaps = 0;
        using var app = App.Material(new GestureDetector(behavior: HitTestBehavior.opaque,
            onTap: () => taps++, onDoubleTap: () => doubleTaps++));
        var at = new Offset(300, 300);
        app.Tap(at);
        app.Wait(400);
        Check.Equal((1, 0), (taps, doubleTaps), "taps and double taps after a single tap");
        // The second tap has to come 40 to 300 ms after the first.
        app.Tap(at);
        app.Wait(60);
        app.Tap(at);
        app.Wait(20);
        App.CheckNoErrors("tapping");
        Check.Equal((1, 1), (taps, doubleTaps), "taps and double taps after two quick taps");
    }

    private static void MultiTap()
    {
        var log = new List<string>();
        MultiTapGestureRecognizer? recognizer = null;
        using var app = App.Material(new Listener(behavior: HitTestBehavior.opaque,
            onPointerDown: down => recognizer!.addPointer(down), child: new SizedBox(width: 400, height: 400)));
        recognizer = app.Run(() => new MultiTapGestureRecognizer(longTapDelay: Duration.Create(milliseconds: 100))
        {
            onTap = _ => log.Add("tap"),
            onLongTapDown = (_, _) => log.Add("long"),
        });
        var at = new Offset(200, 200);
        app.Tap(at);
        Check.Sequence(["tap"], log, "callbacks after a tap");
        app.Down(at);
        app.Wait(200);
        Check.Sequence(["tap", "long"], log, "callbacks after a long tap");
        app.Up(at);
        App.CheckNoErrors("tapping");
        app.Run(recognizer.dispose);
    }

    private static void PointerNumbers()
    {
        var log = new List<(string, long)>();
        using var app = App.Material(new Listener(behavior: HitTestBehavior.opaque,
            onPointerDown: e => log.Add(("down", e.pointer)), onPointerMove: e => log.Add(("move", e.pointer)),
            onPointerUp: e => log.Add(("up", e.pointer)), onPointerCancel: e => log.Add(("cancel", e.pointer)),
            child: new SizedBox(width: 400, height: 400)));
        PointerData Touch(PointerChange change, ulong finger, double x) => new(1, TimeSpan.Zero, change, PointerDeviceKind.touch,
            finger, x, 100, 0, 0, change is PointerChange.down or PointerChange.move ? 1 : 0, pointerIdentifier: finger);
        app.Host.Pointers(Touch(PointerChange.add, 1, 50), Touch(PointerChange.down, 1, 50));
        app.Host.Pointers(Touch(PointerChange.add, 2, 90), Touch(PointerChange.down, 2, 90));
        app.Host.Pointers(Touch(PointerChange.move, 1, 60), Touch(PointerChange.move, 2, 100));
        app.Host.Pointers(Touch(PointerChange.up, 1, 60), Touch(PointerChange.remove, 1, 60));
        // The first finger comes back while the second one is still down.
        app.Host.Pointers(Touch(PointerChange.add, 1, 50), Touch(PointerChange.down, 1, 50));
        app.Host.Pointers(Touch(PointerChange.cancel, 1, 50), Touch(PointerChange.remove, 1, 50));
        app.Host.Pointers(Touch(PointerChange.up, 2, 100), Touch(PointerChange.remove, 2, 100));
        Check.Sequence(["down", "down", "move", "move", "up", "down", "cancel", "up"], log.Select(entry => entry.Item1), "events");
        long[] numbers = [.. log.Where(entry => entry.Item1 == "down").Select(entry => entry.Item2)];
        Check.Equal(3, numbers.Distinct().Count(), "numbers of three contacts");
        Check.Sequence([numbers[0], numbers[1], numbers[0], numbers[2], numbers[1]],
            log.Where(entry => entry.Item1 != "down").Select(entry => entry.Item2), "numbers of what follows each contact");
        App.CheckNoErrors("touching");
    }

    private static void MaterialPage()
    {
        foreach (var platform in new[] { TargetPlatform.android, TargetPlatform.iOS, TargetPlatform.windows })
        {
            using var app = App.Material(new Text("first"), platform: platform);
            app.Run(() => Navigator.of(app.Text("first")).push(new M.MaterialPageRoute<object>(builder: _ => new M.Scaffold(body: new Text("second")))));
            app.Pump(8);
            App.CheckNoErrors($"in the middle of the way in on {platform}");
            app.Settle();
            Check.Near(0, app.Bounds(app.Text("second")).left, $"left edge of the new page on {platform}");
            app.Run(() => Navigator.of(app.Text("second")).pop<object>());
            app.Pump(8);
            App.CheckNoErrors($"in the middle of the way out on {platform}");
            app.Settle();
            Check.Equal(0, app.All<Text>().Count(element => ((Text)element.widget).data == "second"), "second pages after the way back");
            App.CheckNoErrors($"changing pages on {platform}");
        }
    }

    private static void CupertinoMenu()
    {
        var chosen = 0;
        var controller = new MenuController();
        using var app = new App(() => new C.CupertinoApp(home: new Center(child: new C.CupertinoMenuAnchor(controller: controller,
            menuChildren: [new C.CupertinoMenuItem(child: new Text("open"), subtitle: new Text("a file"), onPressed: () => chosen++)],
            child: new SizedBox(width: 100, height: 40)))));
        app.Run(() => controller.open());
        app.Settle();
        App.CheckNoErrors("opening the menu");
        var item = app.Bounds(app.Text("open"));
        Check.That(item.width > 0 && item.height > 0, $"the label has a size: {item}");
        Check.That(app.Bounds(app.Text("a file")).top >= item.bottom, "the subtitle is under the label");
        app.Tap(item.center);
        app.Settle();
        Check.Equal(1, chosen, "times the item was chosen");
        App.CheckNoErrors("choosing the item");
    }

    private static void CupertinoMenuReopen()
    {
        var controller = new MenuController();
        using var app = new App(() => new C.CupertinoApp(home: new Center(child: new C.CupertinoMenuAnchor(controller: controller,
            menuChildren: [new C.CupertinoMenuItem(child: new Text("open"), onPressed: () => { })],
            child: new SizedBox(width: 100, height: 40)))));
        for (var round = 1; round <= 2; round++)
        {
            app.Run(() => controller.open());
            app.Settle();
            // The menu's focus scope still names the element it left when the menu closed.
            App.CheckNoErrors($"opening the menu, round {round}");
            app.Tap(app.Bounds(app.Text("open")).center);
            app.Settle();
            Check.That(!controller.isOpen, $"choosing the item closes the menu, round {round}");
        }
    }

    private static void RadioStates()
    {
        var seen = new List<HashSet<WidgetState>>();
        using var app = App.Material(new M.Radio<string>(value: "a", groupValue: "a", onChanged: null,
            fillColor: WidgetStateProperty.resolveWith<Color?>(states => { seen.Add([.. states]); return new Color(0xff000000); })));
        Check.That(seen.Any(states => states.SetEquals([WidgetState.disabled, WidgetState.selected])), "the fill color is asked for a disabled, selected button");
        App.CheckNoErrors("building the button");
    }

    // These once read a constant of another file, or of a base class, that has the same name.
    private static void CupertinoRadioBorder()
    {
        foreach (var (brightness, enabled, border) in new[]
        {
            (Brightness.light, true, "ffd1d1d6"), (Brightness.light, false, "40000000"),
            (Brightness.dark, true, "40000000"), (Brightness.dark, false, "40000000"),
        })
        {
            using var app = new App(() => new C.CupertinoApp(theme: new C.CupertinoThemeData(brightness: brightness),
                home: new Center(child: new C.CupertinoRadio<string>(value: "a", groupValue: "b", onChanged: enabled ? _ => { } : null))));
            var state = app.Elements().OfType<StatefulElement>().Select(element => (object)element.state)
                .Single(item => item.GetType().Name.StartsWith("_RadioPaintState", StringComparison.Ordinal));
            var painter = Internal.Get(state, "_painter")!;
            Check.Equal(border, $"{((Color)Internal.Get(painter, "borderColor")!).toARGB32():x8}", $"border of a button, {brightness}, enabled: {enabled}");
        }
    }

    private static void SlidingControlCorners()
    {
        using var app = new App(() => new C.CupertinoApp(home: new Center(child: new C.CupertinoSlidingSegmentedControl<string>(
            children: new() { ["a"] = new Text("one"), ["b"] = new Text("two") }, groupValue: "a", onValueChanged: _ => { }))));
        var shape = app.All<Container>(app.One<C.CupertinoSlidingSegmentedControl<string>>())
            .Select(element => ((element.widget as Container)!.decoration as ShapeDecoration)?.shape).OfType<RoundedSuperellipseBorder>().Single();
        Check.Equal(BorderRadius.CreateCircular(9), shape.borderRadius, "corners");
    }

    private static void DrawerFling()
    {
        var scaffold = GlobalKey<M.ScaffoldState>.Create();
        // A drawer does not follow a drag on a desktop.
        using var app = App.Material(new SizedBox(), drawer: new M.Drawer(child: new Text("content")), platform: TargetPlatform.android, scaffold: scaffold);
        var state = app.State(scaffold);
        app.Run(state.openDrawer);
        app.Settle();
        // Neither drag reaches the middle of the drawer, so only the speed can close it.
        void Fling(double speed, bool open)
        {
            const int steps = 10;
            app.Drag(new Offset(250, 300), new Offset(-speed * steps / 60, 0), steps);
            app.Settle();
            Check.Equal(open, state.isDrawerOpen, $"the drawer is open after {speed} pixels per second");
        }
        Fling(360, open: true);
        Fling(370, open: false);
    }

    private static void ContextMenuDrag()
    {
        using var app = new App(() => new C.CupertinoApp(home: new Center(child: new C.CupertinoContextMenu(
            actions: [new C.CupertinoContextMenuAction(child: new Text("action"))], child: new SizedBox(width: 100, height: 100, child: new Text("child"))))));
        app.Down(new Offset(400, 300));
        app.Pump(90);
        app.Up(new Offset(400, 300));
        app.Settle();
        var open = app.Elements().OfType<StatefulElement>()
            .Single(element => element.state.GetType().Name.StartsWith("_ContextMenuRouteStaticState", StringComparison.Ordinal));
        var child = app.Bounds(app.All<Text>(open).Single(element => ((Text)element.widget).data == "child")).center;
        app.Down(child);
        for (var x = 20; x <= 600; x += 20) app.Move(child + new Offset(x, 0));
        Check.Equal(20, ((Animation<Offset>)Internal.Get(open.state, "_moveAnimation")!).value.dx, "horizontal offset of the menu");
        app.Up(child + new Offset(600, 0));
        app.Settle();
    }

    private static void DoubleTapButton()
    {
        var doubleTaps = 0;
        using var app = App.Material(new GestureDetector(behavior: HitTestBehavior.opaque, onDoubleTap: () => doubleTaps++));
        void Click(long button)
        {
            app.Down(new Offset(300, 300), PointerDeviceKind.mouse, button);
            app.Up(new Offset(300, 300), PointerDeviceKind.mouse);
        }
        foreach (var (button, count) in new[] { (1, 1), (2, 1), (4, 1), (1, 2) })
        {
            // The second tap has to come 40 to 300 ms after the first.
            Click(button);
            app.Wait(60);
            Click(button);
            app.Wait(400);
            Check.Equal(count, doubleTaps, $"double taps after two clicks of button {button}");
        }
    }

    private static void SingleLine()
    {
        var controller = new TextEditingController();
        using var app = App.Material(new M.TextField(controller: controller, inputFormatters: [FilteringTextInputFormatter.digitsOnly]));
        app.Run(() => ((EditableTextState)((StatefulElement)app.One<EditableText>()).state)
            .userUpdateTextEditingValue(new TextEditingValue(text: "1a2\n3"), SelectionChangedCause.keyboard));
        Check.Equal("123", controller.text, "text after digits, a letter and a line break were entered");
        App.CheckNoErrors("entering text");
    }

    private static void AutocompleteKeys()
    {
        var selected = new List<string>();
        using var app = App.Material(new M.Autocomplete<string>(onSelected: selected.Add, displayStringForOption: option => option,
            optionsBuilder: _ => new[] { "one", "two", "three" }));
        app.Tap(app.Bounds(app.One<EditableText>()).center);
        app.Settle();
        var state = (EditableTextState)((StatefulElement)app.One<EditableText>()).state;
        app.Run(() => state.userUpdateTextEditingValue(new TextEditingValue(text: "o"), SelectionChangedCause.keyboard));
        app.Settle();
        app.Key(PhysicalKeyboardKey.arrowDown, LogicalKeyboardKey.arrowDown);
        app.Key(PhysicalKeyboardKey.arrowDown, LogicalKeyboardKey.arrowDown);
        app.Settle();
        app.Input.Press(DorotiTextInputAction.done);
        app.Settle();
        Check.Sequence(["three"], selected, "options chosen after two steps down");
        App.CheckNoErrors("choosing an option");
    }

    private static List<Widget> Boxes(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new SizedBox(height: 50, child: new Text($"box {i}")))];

    private static void WheelAnimation()
    {
        var controller = new FixedExtentScrollController();
        using var app = App.Material(new ListWheelScrollView(controller: controller, physics: new FixedExtentScrollPhysics(),
            itemExtent: 50, children: Boxes(20)));
        app.Run(() => DartRuntimePrimitives.Ignore(controller.animateToItem(3, duration: Duration.Create(milliseconds: 200), curve: Curves.linear)));
        app.Settle();
        Check.Equal(3L, controller.selectedItem, "selected item");
        App.CheckNoErrors("animating");
    }

    private static void LoopingWheel()
    {
        var controller = new FixedExtentScrollController();
        using var app = App.Material(ListWheelScrollView.CreateUseDelegate(controller: controller, itemExtent: 50,
            childDelegate: new ListWheelChildLoopingListDelegate(children: Boxes(5))));
        app.Drag(new Offset(400, 300), new Offset(0, 170), hold: 10);
        app.Settle();
        Check.That(controller.offset < -100, $"the wheel turned back past its first item: {controller.offset}");
        Check.That(app.All<Text>().Any(element => ((Text)element.widget).data == "box 4"), "the last item is before the first");
        App.CheckNoErrors("turning");
    }

    private static void ResizingHeader()
    {
        using var app = App.Material(new CustomScrollView(slivers: [
            new SliverResizingHeader(minExtentPrototype: new SizedBox(height: 50), maxExtentPrototype: new SizedBox(height: 200),
                child: new ColoredBox(color: new Color(0xff00ff00), child: SizedBox.CreateExpand(child: new Text("header")))),
            new SliverToBoxAdapter(child: new SizedBox(height: 2000))]));
        App.CheckNoErrors("building the header");
        var parts = 0;
        app.Run(() => app.One<SliverResizingHeader>().findRenderObject()!.visitChildren(_ => parts++));
        Check.Equal(3, parts, "children of the header: itself and its two prototypes");
        Check.Near(200, app.Bounds(app.One<ColoredBox>(app.One<SliverResizingHeader>())).height, "height at first");
        app.Drag(new Offset(400, 500), new Offset(0, -400), hold: 10);
        app.Settle();
        Check.Near(50, app.Bounds(app.One<ColoredBox>(app.One<SliverResizingHeader>())).height, "height after scrolling");
        App.CheckNoErrors("scrolling");
    }

    private static void WidgetInText()
    {
        foreach (var scale in new[] { 1.0, 2.0 })
        {
            using var app = App.Material(new Align(alignment: Alignment.topLeft, child: Text.CreateRich(new TextSpan(children:
                [new TextSpan(text: "before"), new WidgetSpan(child: new Flyer()), new TextSpan(text: "after")]),
                textScaler: TextScaler.CreateLinear(scale))));
            var bounds = app.Bounds(app.One<Flyer>());
            Check.That(bounds.left > 20, $"it stands after the first word: {bounds.left}");
            var paragraph = app.Run(() => (RenderParagraph)app.Elements().Single(element => element.widget is RichText
                && app.All<Flyer>(element).Any()).findRenderObject()!);
            var child = app.Run(() => (RenderBox)app.One<Flyer>().findRenderObject()!);
            var corner = app.Run(() => child.localToGlobal(new Offset(50, 50)));
            Check.Near(50 * scale, corner.dx - bounds.left, $"painted width at text scale {scale}");
            Check.That(paragraph.size.height >= 50 * scale, $"the line is as high as the widget: {paragraph.size.height}");
            App.CheckNoErrors($"laying out at text scale {scale}");
        }
    }

    private sealed class FlyerController() : TextEditingController(text: "ab")
    {
        public override TextSpan buildTextSpan(BuildContext context, TextStyle? style = null, bool withComposing = default!) =>
            new(style: style, children: [new TextSpan(text: "a"), new WidgetSpan(child: new Flyer())]);
    }

    private static void WidgetInEditableText()
    {
        using var app = App.Material(new M.TextField(controller: new FlyerController()));
        App.CheckNoErrors("laying out");
        var bounds = app.Bounds(app.One<Flyer>());
        Check.Equal(new Size(50, 50), bounds.size, "size");
        Check.That(bounds.left > 0, $"it stands after the letter: {bounds.left}");
    }

    private static void AnimatedIconTap()
    {
        var taps = 0;
        using var app = App.Material(new Center(child: new GestureDetector(onTap: () => taps++,
            child: new M.AnimatedIcon(icon: M.AnimatedIcons.menu_arrow, progress: AnimationsLibrary.kAlwaysDismissedAnimation, size: 100))));
        app.Tap(app.Bounds(app.One<M.AnimatedIcon>()).center);
        app.Settle();
        Check.Equal(1, taps, "taps");
        App.CheckNoErrors("tapping");
    }

    private static void RangePickerWeeks()
    {
        using var app = App.Material(new Text("home"));
        // August 2026 starts on a Saturday, so its last two days are in a sixth week.
        app.Run(() => DartRuntimePrimitives.Ignore(M.Date_pickerLibrary.showDateRangePicker(context: app.Text("home"),
            firstDate: new DateTime(2026, 8, 1), lastDate: new DateTime(2026, 8, 31), currentDate: new DateTime(2026, 8, 3))));
        app.Settle();
        string[] days = [.. app.All<Text>().Select(element => ((Text)element.widget).data ?? "")];
        foreach (var day in new[] { "1", "29", "30", "31" }) Check.Equal(1, days.Count(text => text == day), $"times the day {day} is shown");
        App.CheckNoErrors("opening the picker");
    }

    private static void InspectorButton()
    {
        using var app = App.Material(new WidgetInspector(child: new Text("content"), tapBehaviorButtonBuilder: null,
            moveExitWidgetSelectionButtonBuilder: null,
            exitWidgetSelectionButtonBuilder: (_, key, onPressed, _) => new GestureDetector(key: key, onTap: onPressed, child: new Text("exit"))));
        app.Run(() => WidgetsBinding.instance.debugShowWidgetInspectorOverride = true);
        app.Settle();
        try
        {
            Check.Equal(1, app.All<Text>().Count(element => ((Text)element.widget).data == "exit"), "exit buttons");
        }
        finally
        {
            app.Run(() => WidgetsBinding.instance.debugShowWidgetInspectorOverride = false);
        }
        App.CheckNoErrors("showing the inspector");
    }

    private static void Submenu()
    {
        using var app = App.Material(new M.MenuBar(children: [new M.SubmenuButton(child: new Text("File"), menuChildren:
            [new M.SubmenuButton(child: new Text("Recent"), menuChildren: [new M.MenuItemButton(child: new Text("a.txt"), onPressed: () => { })])])]));
        app.Tap(app.Bounds(app.Text("File")).center);
        app.Settle();
        app.Tap(app.Bounds(app.Text("Recent")).center);
        app.Settle();
        app.Text("a.txt");
        App.CheckNoErrors("opening the menus");
    }

    private static void FocusMove()
    {
        var scoped = new ValueNotifier<bool>(false);
        FocusNode inner = new(debugLabel: "inner"), outer = new(debugLabel: "outer");
        var key = new GlobalKey<IState>();
        using var app = App.Material(new ValueListenableBuilder<bool>(valueListenable: scoped, builder: (_, inScope, _) =>
        {
            var field = new Focus(key: key, focusNode: outer, child: new Focus(focusNode: inner, child: new Text("field")));
            return inScope ? new FocusScope(child: field) : field;
        }));
        app.Run(() => inner.requestFocus());
        app.Settle();
        var before = app.Run(() => inner.enclosingScope);
        app.Run(() => scoped.value = true);
        app.Settle();
        App.CheckNoErrors("moving the field into a scope");
        Check.That(!ReferenceEquals(before, app.Run(() => inner.enclosingScope)), "the field is in the new scope");
        Check.That(app.Run(() => !before!.focusedChild?.Equals(inner) ?? true), "the old scope has forgotten the field");
    }

    // In Debug the field's caret reported that it was used after its disposal.
    private static void CloseFocused()
    {
        foreach (var multiline in new[] { false, true })
        {
            var node = new FocusNode();
            var text = new TextEditingController(text: "text");
            using (var app = App.Material(new M.TextField(controller: text, focusNode: node, maxLines: multiline ? null : 1)))
            {
                app.Tap(app.Bounds(app.One<M.TextField>()).center);
                app.Settle();
                Check.That(app.Run(() => node.hasPrimaryFocus), "the field has the focus");
            }
            App.CheckNoErrors($"closing the app, multiline {multiline}");
        }
    }

    private sealed class Closing(List<string> log) : StatefulWidget
    {
        public override IState createState() => new ClosingState(log);
    }

    private sealed class ClosingState(List<string> log) : State<Closing>
    {
        public override Widget build(BuildContext context) => new SizedBox();
        public override void dispose()
        {
            DartAsyncRuntime.scheduleMicrotask(() => log.Add("microtask"));
            log.Add("disposed");
            base.dispose();
        }
    }

    private static void CloseMicrotasks()
    {
        var log = new List<string>();
        using (App.Material(new Column(children: [new Closing(log), new Closing(log)]))) { }
        Check.Sequence(["disposed", "disposed", "microtask", "microtask"], log, "the order");
    }
}
