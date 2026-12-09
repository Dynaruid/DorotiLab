// Adapted from Flutter 3.50.2 widgets/sliver_clip.dart (BSD-3-Clause).
using Doroti.Ui;

namespace Doroti.Framework.Widgets;

public sealed class SliverClipRect(Widget sliver, Key? key = null, CustomClipper<Rect>? clipper = null,
    Clip clipBehavior = Clip.hardEdge, ClipOverlapBehavior clipOverlap = ClipOverlapBehavior.followEdge)
    : SingleChildRenderObjectWidget(key: key, child: sliver)
{
    public override RenderObject createRenderObject(BuildContext context) => new RenderSliverClipRect(clipper, clipBehavior, clipOverlap);

    public override void updateRenderObject(BuildContext context, RenderObject renderObject)
    {
        var target = (RenderSliverClipRect)renderObject;
        target.clipper = clipper;
        target.clipBehavior = clipBehavior;
        target.clipOverlap = clipOverlap;
    }
}

public sealed class SliverClipRRect(Widget sliver, Key? key = null, BorderRadiusGeometry? borderRadius = null,
    CustomClipper<RRect>? clipper = null, Clip clipBehavior = Clip.antiAlias,
    ClipOverlapBehavior clipOverlap = ClipOverlapBehavior.followEdge) : SingleChildRenderObjectWidget(key: key, child: sliver)
{
    public override RenderObject createRenderObject(BuildContext context) =>
        new RenderSliverClipRRect(borderRadius, clipper, clipBehavior, clipOverlap, Directionality.maybeOf(context));

    public override void updateRenderObject(BuildContext context, RenderObject renderObject)
    {
        var target = (RenderSliverClipRRect)renderObject;
        target.clipper = clipper;
        target.clipBehavior = clipBehavior;
        target.clipOverlap = clipOverlap;
        target.borderRadius = borderRadius ?? BorderRadius.zero;
        target.textDirection = Directionality.maybeOf(context);
    }
}
