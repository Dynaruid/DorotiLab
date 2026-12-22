using Doroti.Framework.Foundation;
using Doroti.Framework.Gestures;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;
using M = Doroti.Material;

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
            // Page storage does not see a PageStorageKey<string>.
            builder: (_, value, _) => Rows(value, new PageStorageKey<object>(value)))));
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
        // Without the transition of a Material page, whose scrim still ends in an error (work3.md).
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
}
