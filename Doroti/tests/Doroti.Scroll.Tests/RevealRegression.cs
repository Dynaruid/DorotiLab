using System.Collections.Concurrent;
using System.Reflection;
using Doroti.Framework.Animation;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Runtime;
using Doroti.Ui;

/// <summary>
/// Revealing a widget scrolls every viewport around it. A render object keeps the children its
/// constructor is given.
/// </summary>
internal static class RevealRegression
{
    internal static void Run()
    {
        using var dispatcher = new PlatformDispatcher();
        var host = new Host();
        var view = dispatcher.RegisterView(1, new DorotiViewCapabilities("reveal-regression")
            .Register<IViewHostCapability>(DorotiCapabilityIds.ViewLifecycleMetrics, host)
            .Register<IFrameHostCapability>(DorotiCapabilityIds.ViewFrameDispatch, host)
            .Register<IPlatformEnvironmentHostCapability>(DorotiCapabilityIds.PlatformEnvironment, host)
            .Register<IPlatformMessageHostCapability>(DorotiCapabilityIds.PlatformMessaging, host));
        using var scope = dispatcher.EnterScope();
        using var viewScope = view.EnterInvocationScope();
        using var scheduler = new TestScheduler(dispatcher);
        ConstructorsKeepChildren();
        Console.WriteLine("PASS: render objects keep the children passed to their constructors");
        OneViewport();
        Policies();
        NestedViewports();
        Animation(scheduler);
        ShowOnScreen();
        WheelAndPages();
        FocusTraversal();
        TwoDimensions();
        Console.WriteLine("PASS: ensureVisible, showOnScreen and focus traversal reveal their target in every kind of viewport");
    }

    // A render object keeps the children passed to its constructor --------------------------------

    private static void ConstructorsKeepChildren()
    {
        var offset = ViewportOffset.CreateFixed(0);
        static RenderBox Box() => new RenderConstrainedBox(additionalConstraints: BoxConstraints.CreateTight(new Size(30, 10)));
        static RenderSliver Sliver() => new RenderSliverToBoxAdapter(child: Box());

        foreach (var create in new Func<List<RenderBox>, RenderObject>[]
        {
            children => new RenderFlex(children: children),
            children => new RenderStack(children: children),
            children => new RenderIndexedStack(children: children),
            children => new RenderWrap(children: children),
            children => new RenderListBody(children: children),
            children => new RenderFlow(children: children, @delegate: new TestFlow()),
            children => new RenderCustomMultiChildLayoutBox(children: children, @delegate: new TestLayout()),
            children => new RenderParagraph(new TextSpan(text: "text"), textDirection: TextDirection.ltr, children: children),
            children => new RenderListWheelViewport(new NoWheelChildren(), offset, itemExtent: 10, children: children),
            children => Internal("_RenderOverflowBar__overflow_bar", ("children", children), ("textDirection", TextDirection.ltr)),
            children => Internal("_RenderTheater__overlay", ("children", children), ("textDirection", TextDirection.ltr), ("alwaysSizeToContent", false)),
        })
        {
            List<RenderBox> children = [Box(), Box(), Box()];
            CheckChildren(create(children), children);
        }

        var handle = new SliverOverlapAbsorberHandle();
        foreach (var create in new Func<List<RenderSliver>, RenderObject>[]
        {
            children => new RenderViewport(crossAxisDirection: AxisDirection.right, offset: offset, children: children),
            children => new RenderShrinkWrappingViewport(crossAxisDirection: AxisDirection.right, offset: offset, children: children),
            children => new RenderNestedScrollViewViewport(crossAxisDirection: AxisDirection.right, offset: offset, handle: handle, children: children),
        })
        {
            List<RenderSliver> children = [Sliver(), Sliver(), Sliver()];
            var viewport = create(children);
            CheckChildren(viewport, children);
            if (viewport is RenderViewport { center: var center })
                Check(ReferenceEquals(center, children[0]), $"{viewport.GetType().Name} starts at its first child");
        }
        List<RenderSliver> slivers = [Sliver(), Sliver()];
        Check(ReferenceEquals(new RenderViewport(crossAxisDirection: AxisDirection.right, offset: offset, children: slivers,
            center: slivers[1]).center, slivers[1]), "an explicit center is kept");

        foreach (var create in new Func<RenderBox, RenderObject>[]
        {
            child => new RenderPadding(padding: EdgeInsets.CreateAll(1), child: child),
            child => new RenderPositionedBox(child: child, textDirection: TextDirection.ltr),
            child => new RenderRotatedBox(1, child: child),
            child => new RenderSliverToBoxAdapter(child: child),
            child => Internal("_RenderSingleChildViewport__single_child_scroll_view", ("offset", offset), ("child", child), ("clipBehavior", Clip.hardEdge)),
        })
        {
            var child = Box();
            CheckChildren(create(child), [child]);
        }
        foreach (var create in new Func<RenderSliver, RenderObject>[]
        {
            child => new RenderSliverPadding(padding: EdgeInsets.CreateAll(1), child: child),
            child => new RenderSliverOpacity(sliver: child),
            child => new RenderSliverIgnorePointer(sliver: child),
            child => new RenderSliverOffstage(sliver: child),
            child => new RenderSliverOverlapAbsorber(handle, sliver: child),
        })
        {
            var child = Sliver();
            CheckChildren(create(child), [child]);
        }

        var row = new RenderFlex(children: [Box(), Box()], textDirection: TextDirection.ltr, mainAxisSize: MainAxisSize.min);
        row.layout(new BoxConstraints(), parentUsesSize: true);
        Check(row.size == new Size(60, 10), "children from the constructor are laid out");
    }

    private static void CheckChildren(RenderObject parent, IReadOnlyList<RenderObject> expected)
    {
        var actual = new List<RenderObject>();
        parent.visitChildren(actual.Add);
        Check(actual.SequenceEqual(expected) && expected.All(child => ReferenceEquals(child.parent, parent)),
            $"{parent.GetType().Name} keeps the children passed to its constructor");
    }

    private static RenderObject Internal(string type, params (string Name, object Value)[] arguments)
    {
        var constructor = typeof(Scrollable).Assembly.GetType("Doroti.Framework.Widgets." + type)!
            .GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
        var named = arguments.ToDictionary(argument => argument.Name, argument => argument.Value);
        return (RenderObject)constructor.Invoke([.. constructor.GetParameters().Select(parameter =>
            named.TryGetValue(parameter.Name!, out var value) ? value
                : parameter.ParameterType.IsEnum ? Enum.ToObject(parameter.ParameterType, parameter.DefaultValue!)
                : parameter.DefaultValue)]);
    }

    // Revealing ------------------------------------------------------------------------------------

    private const double Extent = 100;
    private const double Item = 40;

    private static void OneViewport()
    {
        foreach (var direction in Enum.GetValues<AxisDirection>())
        foreach (var list in new[] { false, true })
        {
            var axis = Basic_typesLibrary.axisDirectionToAxis(direction);
            var reverse = direction is AxisDirection.up or AxisDirection.left;
            var controller = new ScrollController();
            var keys = Keys(10);
            var items = keys.Select(key => Sized(axis, Item, key)).ToList();
            // Every item is built, so that a hidden one has a context to reveal.
            using var tree = new Tree(list
                ? new ListView(scrollDirection: axis, reverse: reverse, controller: controller, children: items, cacheExtent: 1000)
                : new SingleChildScrollView(scrollDirection: axis, reverse: reverse, controller: controller,
                    child: axis == Axis.vertical
                        ? new Column(children: reverse ? [.. Enumerable.Reverse(items)] : items)
                        : new Row(children: reverse ? [.. Enumerable.Reverse(items)] : items)));
            var name = $"{(list ? "ListView" : "SingleChildScrollView")} {direction}";
            // Item 5 covers 200 to 240 of 400, in a viewport of 100.
            foreach (var (alignment, expected) in new[] { (0.0, 200.0), (0.5, 170.0), (1.0, 140.0) })
            {
                Scrollable.ensureVisible(keys[5].currentContext!, alignment: alignment);
                tree.Flush();
                Near(controller.position.pixels, expected, $"{name} aligns the item to {alignment}");
            }
            Scrollable.ensureVisible(keys[9].currentContext!);
            Near(controller.position.pixels, 300, $"{name} stops at its end");
            tree.Flush();
            Scrollable.ensureVisible(keys[0].currentContext!, alignment: 1);
            Near(controller.position.pixels, 0, $"{name} stops at its start");
        }
    }

    private static void Policies()
    {
        var controller = new ScrollController();
        var keys = Keys(10);
        using var tree = new Tree(new ListView(controller: controller, children: [.. keys.Select(key => Sized(Axis.vertical, Item, key))],
            cacheExtent: 1000));
        void Reveal(double from, int item, ScrollPositionAlignmentPolicy policy, double expected, string message)
        {
            controller.jumpTo(from);
            tree.Flush();
            Scrollable.ensureVisible(keys[item].currentContext!, alignmentPolicy: policy);
            Near(controller.position.pixels, expected, message);
        }
        Reveal(0, 5, ScrollPositionAlignmentPolicy.keepVisibleAtEnd, 140, "an item after the viewport moves to its end");
        Reveal(190, 5, ScrollPositionAlignmentPolicy.keepVisibleAtEnd, 190, "a visible item stays where it is");
        Reveal(300, 5, ScrollPositionAlignmentPolicy.keepVisibleAtStart, 200, "an item before the viewport moves to its start");
        Reveal(150, 5, ScrollPositionAlignmentPolicy.keepVisibleAtStart, 150, "a visible item stays where it is");
    }

    private static void NestedViewports()
    {
        var outer = new ScrollController();
        var inner = new ScrollController();
        var keys = Keys(10);
        using var tree = new Tree(new ListView(controller: outer, cacheExtent: 1000, children:
        [
            Sized(Axis.vertical, 300),
            Sized(Axis.vertical, Item, child: new SingleChildScrollView(scrollDirection: Axis.horizontal, controller: inner,
                child: new Row(children: [.. keys.Select(key => Sized(Axis.horizontal, Item, key))]))),
            Sized(Axis.vertical, 300),
        ]));
        Scrollable.ensureVisible(keys[5].currentContext!);
        Check((outer.position.pixels, inner.position.pixels) == (300, 200), "both nested viewports scroll to the target");
    }

    private static void Animation(TestScheduler scheduler)
    {
        // Futures resume through the dispatcher's queue, which a host would drain.
        var queue = new BlockingCollection<Action>();
        using var posts = DorotiExecutionContext.EnterDispatcher(action => queue.TryAdd(action), CancellationToken.None);
        var outer = new ScrollController();
        var inner = new ScrollController();
        var keys = Keys(10);
        using var tree = new Tree(new ListView(controller: outer, cacheExtent: 1000, children:
        [
            Sized(Axis.vertical, 300),
            Sized(Axis.vertical, Item, child: new SingleChildScrollView(scrollDirection: Axis.horizontal, controller: inner,
                child: new Row(children: [.. keys.Select(key => Sized(Axis.horizontal, Item, key))]))),
            Sized(Axis.vertical, 300),
        ]));
        var done = Scrollable.ensureVisible(keys[5].currentContext!, duration: Duration.Create(milliseconds: 100), curve: Curves.linear);
        var midway = (0.0, 0.0);
        for (var time = 0; time <= 120; time += 10)
        {
            scheduler.handleBeginFrame(Duration.Create(milliseconds: 1000 + time));
            scheduler.handleDrawFrame();
            tree.Flush();
            if (time == 50) midway = (outer.position.pixels, inner.position.pixels);
        }
        Check(midway is ( > 100 and < 200, > 60 and < 140), $"both nested viewports animate, halfway at {midway}");
        Check((outer.position.pixels, inner.position.pixels) == (300, 200), "both nested animations reach the target");
        while (!done.asTask().IsCompleted && queue.TryTake(out var action, TimeSpan.FromSeconds(5))) action();
        Check(SpinWait.SpinUntil(() => done.asTask().IsCompletedSuccessfully, TimeSpan.FromSeconds(5)),
            "the returned future completes after both animations");
    }

    private static void ShowOnScreen()
    {
        var outer = new ScrollController();
        var inner = new ScrollController();
        var key = new GlobalKey<IState>[1];
        key[0] = Keys(1)[0];
        using var tree = new Tree(new SingleChildScrollView(controller: outer, child: new Column(children:
        [
            Sized(Axis.vertical, 300),
            Sized(Axis.vertical, 200, child: new SingleChildScrollView(controller: inner, child: new Column(children:
                [Sized(Axis.vertical, 150), Sized(Axis.vertical, 20, key[0]), Sized(Axis.vertical, 230)]))),
            Sized(Axis.vertical, 300),
        ])));
        // The inner viewport already shows the target 150 below its top, so only the outer one moves.
        key[0].currentContext!.findRenderObject()!.showOnScreen();
        Check((outer.position.pixels, inner.position.pixels) == (370, 0),
            $"a target visible in the inner viewport is revealed in the outer one, not {(outer.position.pixels, inner.position.pixels)}");
    }

    private static void WheelAndPages()
    {
        var wheel = new FixedExtentScrollController();
        var keys = Keys(5);
        using (var tree = new Tree(new ListWheelScrollView(controller: wheel, itemExtent: Item,
            children: [.. keys.Select(key => Sized(Axis.vertical, Item, key))])))
        {
            Scrollable.ensureVisible(keys[1].currentContext!);
            Near(wheel.position.pixels, Item, "a wheel brings the item to its center");
        }
        var pages = new PageController();
        keys = Keys(3);
        using (var tree = new Tree(new PageView(controller: pages, allowImplicitScrolling: true,
            children: [.. keys.Select(key => new Center(child: new SizedBox(key: key, width: 10, height: 10)))])))
        {
            Scrollable.ensureVisible(keys[1].currentContext!, alignment: 0.5);
            Near(pages.position.pixels, Extent, "a page view turns to the page of the target");
        }
    }

    private static void TwoDimensions()
    {
        var horizontal = new ScrollController();
        var vertical = new ScrollController();
        var key = Keys(1)[0];
        using var tree = new Tree(new TwoDimensionalScrollable(
            horizontalDetails: new ScrollableDetails(AxisDirection.right, controller: horizontal),
            verticalDetails: new ScrollableDetails(AxisDirection.down, controller: vertical),
            viewportBuilder: (_, verticalOffset, horizontalOffset) => new TestViewport(verticalOffset, horizontalOffset, key)));
        Scrollable.ensureVisible(key.currentContext!);
        Check((horizontal.position.pixels, vertical.position.pixels) == (150, 250), "both axes scroll to the target");
    }

    private static void FocusTraversal()
    {
        var controller = new ScrollController();
        var nodes = Enumerable.Range(0, 10).Select(_ => new FocusNode()).ToArray();
        using var tree = new Tree(new FocusTraversalGroup(child: new ListView(controller: controller, cacheExtent: 1000,
            children: [.. nodes.Select(node => new Focus(focusNode: node, includeSemantics: false, child: Sized(Axis.vertical, Item)))])));
        FocusTraversalPolicy.defaultTraversalRequestFocusCallback(nodes[5], alignmentPolicy: ScrollPositionAlignmentPolicy.keepVisibleAtEnd);
        Near(controller.position.pixels, 140, "moving the focus reveals the focused item");
        tree.Flush();
        FocusTraversalPolicy.defaultTraversalRequestFocusCallback(nodes[1], alignmentPolicy: ScrollPositionAlignmentPolicy.keepVisibleAtStart);
        Near(controller.position.pixels, 40, "moving the focus back reveals the item at the start");

        var action = new DirectionalFocusAction();
        for (var i = 0; i < 3; i++)
        {
            tree.Flush();
            Check(action.invoke(new DirectionalFocusIntent(TraversalDirection.down)) is null, "an arrow key moves the focus without a result");
        }
        tree.Flush();
        Check(nodes[4].hasPrimaryFocus, "three arrow keys move the focus by three items");
        Near(controller.position.pixels, 100, "arrow keys reveal the focused item");
    }

    private static GlobalKey<IState>[] Keys(int count) =>
        [.. Enumerable.Range(0, count).Select(_ => GlobalKey<IState>.Create())];

    private static Widget Sized(Axis axis, double extent, Key? key = null, Widget? child = null) => axis == Axis.vertical
        ? new SizedBox(key: key, height: extent, width: Extent, child: child)
        : new SizedBox(key: key, width: extent, height: Extent, child: child);

    private static void Near(double actual, double expected, string message) =>
        Check(Math.Abs(actual - expected) < 1e-6, $"{message}: expected {expected}, got {actual}");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    /// <summary>A widget tree in a view of 100 by 100, laid out without a host.</summary>
    private sealed class Tree : IDisposable
    {
        private readonly FocusManager _focus = new();
        private readonly BuildOwner _owner;
        private readonly WidgetsBinding? _previousBinding = WidgetsBinding._instance;
        private readonly FlutterExceptionHandler? _previousError = FlutterError.onError;
        private readonly List<FlutterErrorDetails> _errors = [];
        private readonly RenderProxyBox _container = new();
        private readonly PipelineOwner _pipeline;
        private readonly RenderObjectToWidgetElement<RenderBox> _root;

        internal Tree(Widget child)
        {
            _owner = new BuildOwner(focusManager: _focus);
            var binding = DispatchProxy.Create<WidgetsBinding, BindingProxy>();
            ((BindingProxy)binding).Owner = _owner;
            WidgetsBinding._instance = binding;
            FlutterError.onError = _errors.Add;
            _pipeline = new PipelineOwner { rootNode = _container };
            _root = Adapter(new MediaQuery(data: new MediaQueryData(size: new Size(Extent, Extent)),
                child: new Directionality(textDirection: TextDirection.ltr,
                    child: new ScrollConfiguration(behavior: new PlainScrollBehavior(), child: child)))).attachToRenderTree(_owner);
            typeof(RenderObject).GetProperty("_constraints", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(_container, BoxConstraints.CreateTight(new Size(Extent, Extent)));
            _container.scheduleInitialLayout();
            Flush();
        }

        private RenderObjectToWidgetAdapter<RenderBox> Adapter(Widget? child) => new(container: _container, child: child);

        internal void Flush()
        {
            _owner.buildScope(_root);
            _pipeline.flushLayout();
            _owner.finalizeTree();
            _focus.applyFocusChangesIfNeeded();
            if (_errors.Count != 0)
                throw new InvalidOperationException("The tree reported a framework error.", _errors[0].exceptionThrown);
        }

        public void Dispose()
        {
            Adapter(null).attachToRenderTree(_owner, _root);
            _owner.buildScope(_root);
            _owner.finalizeTree();
            _pipeline.rootNode = null;
            _root.deactivate();
            _root.unmount();
            FlutterError.onError = _previousError;
            WidgetsBinding._instance = _previousBinding;
            _pipeline.dispose();
            // This headless owner never registers platform keyboard handlers.
            _focus.rootScope.dispose();
        }
    }

    private sealed class PlainScrollBehavior : ScrollBehavior
    {
        public override Widget buildScrollbar(BuildContext context, Widget child, ScrollableDetails details) => child;
        public override Widget buildOverscrollIndicator(BuildContext context, Widget child, ScrollableDetails details) => child;
        public override ScrollPhysics getScrollPhysics(BuildContext context) => new ClampingScrollPhysics();
    }

    public class BindingProxy : DispatchProxy
    {
        internal BuildOwner Owner = null!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            "get_buildOwner" => Owner,
            "get_focusManager" => Owner.focusManager,
            "get_platformDispatcher" => ServicesBinding.instance.platformDispatcher,
            _ => throw new NotSupportedException(method?.Name),
        };
    }

    private sealed class TestScheduler(PlatformDispatcher dispatcher) : ServicesBinding(dispatcher)
    {
        public override void scheduleFrame() { }
    }

    private sealed class Host : IViewHostCapability, IFrameHostCapability, IPlatformEnvironmentHostCapability, IPlatformMessageHostCapability
    {
        public ViewMetrics Metrics { get; } = new(new Size(Extent, Extent), 1, new(), new(), new(), AppLifecycleState.resumed, 1, 1);
        public DorotiViewEpoch ViewEpoch { get; } = new(1, 1, 1, Extent, Extent, (int)Extent, (int)Extent, 1, 1, 0);
        public PlatformConfiguration Configuration { get; } = new([], Brightness.light, false, false, HostOperatingSystem.windows);
        public event Action<ViewMetrics>? MetricsChanged { add { } remove { } }
        public event Action<AppLifecycleState>? LifecycleChanged { add { } remove { } }
        public event Action? CloseRequested { add { } remove { } }
        public event Action? Closed { add { } remove { } }
        public event Action<PlatformConfiguration>? ConfigurationChanged { add { } remove { } }
        public void ScheduleFrame(Action<TimeSpan> callback) { }
        public ValueTask<ReadOnlyMemory<byte>?> SendAsync(string channel, ReadOnlyMemory<byte>? data,
            CancellationToken cancellationToken = default) => ValueTask.FromResult<ReadOnlyMemory<byte>?>(null);
        public void SetMessageHandler(string channel, PlatformMessageHandler? handler) { }
        public void Show() { }
        public void Resize(Size logicalSize) { }
        public void Close() { }
        public void Dispose() { }
    }

    private sealed class TestFlow : FlowDelegate
    {
        public override void paintChildren(FlowPaintingContext context) { }
        public override bool shouldRepaint(FlowDelegate oldDelegate) => false;
    }

    private sealed class TestLayout : MultiChildLayoutDelegate
    {
        public override void performLayout(Size size) { }
        public override bool shouldRelayout(MultiChildLayoutDelegate oldDelegate) => false;
    }

    private sealed class NoWheelChildren : ListWheelChildManager
    {
        public long? childCount => 0;
        public bool childExistsAt(long index) => false;
        public void createChild(long index, RenderBox? after) { }
        public void removeChild(RenderBox child) { }
    }

    private sealed class TestViewport(ViewportOffset vertical, ViewportOffset horizontal, Key key) : TwoDimensionalViewport(
        verticalOffset: vertical, verticalAxisDirection: AxisDirection.down,
        horizontalOffset: horizontal, horizontalAxisDirection: AxisDirection.right,
        @delegate: new TwoDimensionalChildBuilderDelegate((_, _) => new SizedBox(key: key), addAutomaticKeepAlives: false),
        mainAxis: Axis.vertical)
    {
        public override RenderObject createRenderObject(BuildContext context) =>
            new TestRenderViewport(this, (TwoDimensionalChildManager)context);
        public override void updateRenderObject(BuildContext context, RenderObject renderObject) { }
    }

    /// <summary>One child of 50 by 50 at (150, 250), in content of 400 by 400.</summary>
    private sealed class TestRenderViewport(TestViewport widget, TwoDimensionalChildManager manager)
        : RenderTwoDimensionalViewport(widget.horizontalOffset, widget.horizontalAxisDirection,
            widget.verticalOffset, widget.verticalAxisDirection, widget.@delegate, widget.mainAxis, manager)
    {
        public override void layoutChildSequence()
        {
            var child = buildOrObtainChildFor(new ChildVicinity(xIndex: 0, yIndex: 0))!;
            child.layout(BoxConstraints.CreateTight(new Size(50, 50)), parentUsesSize: true);
            parentDataOf(child).layoutOffset = new Offset(150 - horizontalOffset.pixels, 250 - verticalOffset.pixels);
            horizontalOffset.applyContentDimensions(0, 400 - Extent);
            verticalOffset.applyContentDimensions(0, 400 - Extent);
        }
    }
}
