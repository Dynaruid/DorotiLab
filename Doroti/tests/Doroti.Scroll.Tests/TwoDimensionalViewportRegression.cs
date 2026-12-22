using System.Reflection;
using Doroti.Framework.Foundation;
using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Ui;

/// <summary>A two-dimensional viewport pushes its clip layer only while it cuts off a painted child.</summary>
internal static class TwoDimensionalViewportRegression
{
    private const double Extent = 200;

    internal static void Run()
    {
        using var dispatcher = new PlatformDispatcher();
        using var scope = dispatcher.EnterScope();
        var focus = new FocusManager();
        var owner = new BuildOwner(focusManager: focus);
        var binding = DispatchProxy.Create<WidgetsBinding, BindingProxy>();
        ((BindingProxy)binding).Owner = owner;
        var previousBinding = WidgetsBinding._instance;
        WidgetsBinding._instance = binding;
        var errors = new List<FlutterErrorDetails>();
        var previousError = FlutterError.onError;
        FlutterError.onError = errors.Add;
        var container = new RenderRepaintBoundary();
        var pipeline = new PipelineOwner { rootNode = container };
        var root = new RenderObjectToWidgetAdapter<RenderBox>(container: container, child: new TestViewport())
            .attachToRenderTree(owner);
        try
        {
            typeof(RenderObject).GetProperty("_constraints", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(container, BoxConstraints.CreateTight(new Size(Extent, Extent)));
            container.scheduleInitialLayout();
            var rootLayer = new OffsetLayer();
            rootLayer.attach(container);
            container.scheduleInitialPaint(rootLayer);
            var viewport = (TestRenderViewport)container.child!;

            // Lays the children out again and paints the real layer tree. Every child is
            // a repaint boundary, so a clip appears as a layer, and so are the root and the
            // viewport itself, which are not counted as painted children.
            (bool Clips, int Painted) Paint(params Rect[] children)
            {
                viewport.Children = children;
                viewport.markNeedsLayout();
                pipeline.flushLayout();
                owner.finalizeTree();
                pipeline.flushCompositingBits();
                pipeline.flushPaint();
                if (errors.Count != 0)
                    throw new InvalidOperationException("The viewport reported a framework error.", errors[0].exceptionThrown);
                var layers = Layers(container.layer!).ToArray();
                return (layers.OfType<ClipRectLayer>().Any(), layers.OfType<OffsetLayer>().Count() - 2);
            }

            var inside = Rect.fromLTWH(10, 20, 50, 60);
            Check(Paint(inside) == (false, 1), "a child that fits needs no clip");
            Check(Paint(Rect.fromLTWH(0, 0, Extent, Extent)) == (false, 1), "a child that fills the viewport exactly needs no clip");
            foreach (var (side, child) in new[]
            {
                ("left", Rect.fromLTWH(-10, 20, 50, 60)), ("top", Rect.fromLTWH(10, -20, 50, 60)),
                ("right", Rect.fromLTWH(170, 20, 50, 60)), ("bottom", Rect.fromLTWH(10, 170, 50, 60)),
            })
            {
                Check(Paint(inside, child) == (true, 2), $"a child cut off at the {side} is clipped");
                Check(Paint(child, inside) == (true, 2), $"a later child that fits keeps the clip for one cut off at the {side}");
                Check(Paint(inside) == (false, 1), $"the clip goes away once nothing is cut off at the {side}");
            }
            Check(Paint(inside, Rect.fromLTWH(500, 20, 50, 60)) == (false, 1), "a cached child outside the viewport is not painted and needs no clip");
            Check(Paint(inside, Rect.fromLTWH(190, 190, 0, 60)) == (false, 1), "an empty child is not painted and needs no clip");

            viewport.horizontalAxisDirection = AxisDirection.left;
            viewport.verticalAxisDirection = AxisDirection.up;
            Check(Paint(inside) == (false, 1) && Paint(Rect.fromLTWH(170, 20, 50, 60)) == (true, 1),
                "reversed axes follow the same rule");
            viewport.clipBehavior = Clip.none;
            Check(Paint(Rect.fromLTWH(170, 20, 50, 60)) == (false, 1), "Clip.none never clips");
        }
        finally
        {
            new RenderObjectToWidgetAdapter<RenderBox>(container: container).attachToRenderTree(owner, root);
            owner.buildScope(root);
            owner.finalizeTree();
            pipeline.rootNode = null;
            root.deactivate();
            root.unmount();
            FlutterError.onError = previousError;
            WidgetsBinding._instance = previousBinding;
            pipeline.dispose();
            // This headless owner never registers platform keyboard handlers.
            focus.rootScope.dispose();
        }
        Console.WriteLine("PASS: a two-dimensional viewport clips only while it cuts off a painted child");
    }

    private static IEnumerable<Layer> Layers(Layer layer)
    {
        yield return layer;
        for (var child = (layer as ContainerLayer)?.firstChild; child is not null; child = child.nextSibling)
            foreach (var nested in Layers(child)) yield return nested;
    }

    private sealed class TestViewport() : TwoDimensionalViewport(
        verticalOffset: Position(AxisDirection.down), verticalAxisDirection: AxisDirection.down,
        horizontalOffset: Position(AxisDirection.right), horizontalAxisDirection: AxisDirection.right,
        @delegate: new TwoDimensionalChildBuilderDelegate((_, _) => new SizedBox(), addAutomaticKeepAlives: false),
        mainAxis: Axis.vertical)
    {
        public override RenderObject createRenderObject(BuildContext context) =>
            new TestRenderViewport(this, (TwoDimensionalChildManager)context);
        public override void updateRenderObject(BuildContext context, RenderObject renderObject) { }

        // The viewport asserts in debug that its offsets are scroll positions.
        private static ScrollPositionWithSingleContext Position(AxisDirection direction) =>
            new(new ClampingScrollPhysics(), new StillContext(direction), keepScrollOffset: false);
    }

    private sealed class StillContext(AxisDirection direction) : ScrollContext
    {
        public AxisDirection axisDirection => direction;
        public double devicePixelRatio => 1;
        public BuildContext? notificationContext => null;
        public BuildContext storageContext => throw new NotSupportedException();
        public Doroti.Framework.Scheduler.TickerProvider vsync => throw new NotSupportedException();
        public void setIgnorePointer(bool value) { }
        public void setCanDrag(bool value) { }
        public void setSemanticsActions(HashSet<SemanticsAction> actions) { }
        public void saveOffset(double offset) { }
    }

    private sealed class TestRenderViewport(TestViewport widget, TwoDimensionalChildManager manager)
        : RenderTwoDimensionalViewport(widget.horizontalOffset, widget.horizontalAxisDirection,
            widget.verticalOffset, widget.verticalAxisDirection, widget.@delegate, widget.mainAxis, manager)
    {
        internal Rect[] Children = [];

        public override void layoutChildSequence()
        {
            for (var i = 0; i < Children.Length; i++)
            {
                var child = buildOrObtainChildFor(new ChildVicinity(xIndex: i, yIndex: 0))!;
                child.layout(BoxConstraints.CreateTight(Children[i].size), parentUsesSize: true);
                parentDataOf(child).layoutOffset = Children[i].topLeft;
            }
            horizontalOffset.applyContentDimensions(0, 0);
            verticalOffset.applyContentDimensions(0, 0);
        }
    }

    public class BindingProxy : DispatchProxy
    {
        internal BuildOwner Owner = null!;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            "get_buildOwner" => Owner,
            _ => throw new NotSupportedException(method?.Name),
        };
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
