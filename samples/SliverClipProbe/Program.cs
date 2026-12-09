using Doroti.Framework.Painting;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Ui;

var content = new SliverToBoxAdapter(child: new SizedBox(height: 240));
SingleChildRenderObjectWidget[] widgets = [
    new SliverClipRect(sliver: content),
    new SliverClipRRect(sliver: content, borderRadius: BorderRadius.CreateCircular(12))
];

foreach (var widget in widgets)
{
    var clip = (RenderProxySliver)widget.createRenderObject(widget.createElement());
    var leaf = new HitSurface();
    clip.child = leaf;
    foreach (var scroll in new[] { 0, 32 })
    {
        clip.layout(new SliverConstraints(AxisDirection.down, GrowthDirection.forward, ScrollDirection.idle,
            scroll, 0, overlap: 16, remainingPaintExtent: 100, crossAxisExtent: 80,
            crossAxisDirection: AxisDirection.right, viewportMainAxisExtent: 100, remainingCacheExtent: 100, cacheOrigin: 0));
        var context = new ClipRecorder();
        clip.paint(context, Offset.zero);
        var expected = Rect.fromLTRB(0, 16, 80, 240 - scroll);
        if (context.Bounds != expected || clip.describeApproximatePaintClip(leaf) != expected)
            throw new Exception($"Paint or semantics differ at scroll offset {scroll}.");
        bool Hit(double x, double y) => clip.hitTest(new SliverHitTestResult(), y, x);
        if (Hit(40, 8) || !Hit(40, 30) || Hit(1, 17) != (widget is SliverClipRect))
            throw new Exception($"Wrong clipped hit at scroll offset {scroll}.");
    }
}
var reverse = new RenderSliverClipRect { child = new HitSurface() };
reverse.layout(new SliverConstraints(AxisDirection.down, GrowthDirection.reverse, ScrollDirection.idle,
    0, 0, overlap: 16, remainingPaintExtent: 100, crossAxisExtent: 80,
    crossAxisDirection: AxisDirection.right, viewportMainAxisExtent: 100, remainingCacheExtent: 100, cacheOrigin: 0));
if (reverse.describeApproximatePaintClip(reverse.child!)?.bottom != 84 ||
    reverse.hitTest(new SliverHitTestResult(), 8, 40) || !reverse.hitTest(new SliverHitTestResult(), 30, 40))
    throw new Exception("Reverse growth must clip the trailing physical edge.");
reverse.clipBehavior = Clip.none;
if (reverse.describeApproximatePaintClip(reverse.child!) != null || !reverse.hitTest(new SliverHitTestResult(), 8, 40))
    throw new Exception("Disabling clipping must expose the child.");
var oversized = RRect.fromRectAndRadius(Rect.fromLTWH(0, 0, 20, 40), Radius.circular(50)).scaleRadii();
if (oversized.tlRadiusX != 10 || oversized.brRadiusY != 10 || !oversized.contains(new Offset(10, 10)))
    throw new Exception("Corner radii must scale proportionally to fit the shorter side.");
Console.WriteLine("Passed rectangular and rounded sliver paint, hit, semantics, reverse growth and radius checks.");

sealed class HitSurface : RenderSliver
{
    public override void performLayout() =>
        geometry = new SliverGeometry(scrollExtent: 240, paintExtent: 100, maxPaintExtent: 240);
    public override bool hitTestSelf(double mainAxisPosition, double crossAxisPosition) => true;
}

sealed class ClipRecorder() : PaintingContext(new ContainerLayer(), Rect.zero)
{
    public Rect? Bounds { get; private set; }
    public override ClipRectLayer? pushClipRect(bool needsCompositing, Offset offset, Rect clipRect,
        Action<PaintingContext, Offset> painter, Clip clipBehavior = Clip.hardEdge, ClipRectLayer? oldLayer = null)
    {
        Bounds = clipRect;
        return null;
    }

    public override ClipRRectLayer? pushClipRRect(bool needsCompositing, Offset offset, Rect bounds, RRect clipRRect,
        Action<PaintingContext, Offset> painter, Clip clipBehavior = Clip.antiAlias, ClipRRectLayer? oldLayer = null)
    {
        Bounds = clipRRect.outerRect;
        return null;
    }
}
