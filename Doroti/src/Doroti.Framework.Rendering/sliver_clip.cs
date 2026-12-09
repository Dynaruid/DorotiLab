// Adapted from Flutter 3.50.2 rendering/sliver_clip.dart (BSD-3-Clause).
using Doroti.Ui;

namespace Doroti.Framework.Rendering;

public enum ClipOverlapBehavior { none, followEdge, preserveShape }

public abstract class RenderSliverCustomClip<T> : RenderProxySliver
{
    private CustomClipper<T>? _clipper;
    private Clip _behavior;
    private ClipOverlapBehavior _overlap;
    private RRect? _shape;

    protected RenderSliverCustomClip(CustomClipper<T>? clipper, Clip behavior, ClipOverlapBehavior overlap)
    {
        _clipper = clipper;
        _behavior = behavior;
        _overlap = overlap;
    }

    public CustomClipper<T>? clipper
    {
        get => _clipper;
        set
        {
            if (ReferenceEquals(value, _clipper)) return;
            var previous = _clipper;
            if (attached) previous?.removeListener(invalidateClip);
            _clipper = value;
            if (attached) value?.addListener(invalidateClip);
            if (value is null || previous is null || value.GetType() != previous.GetType() || value.shouldReclip(previous))
                invalidateClip();
        }
    }

    public Clip clipBehavior
    {
        get => _behavior;
        set { if (_behavior != value) { _behavior = value; invalidateClip(); } }
    }
    public ClipOverlapBehavior clipOverlap
    {
        get => _overlap;
        set { if (_overlap != value) { _overlap = value; invalidateClip(); } }
    }

    protected void invalidateClip()
    {
        _shape = null;
        markNeedsPaint();
        markNeedsSemanticsUpdate();
    }

    public override void attach(PipelineOwner owner) { base.attach(owner); _clipper?.addListener(invalidateClip); }
    public override void detach() { _clipper?.removeListener(invalidateClip); base.detach(); }
    public override void performLayout() { base.performLayout(); _shape = null; }

    protected abstract RRect buildShape(Rect bounds);
    protected abstract ContainerLayer? paintShape(PaintingContext context, Offset offset, RRect shape);

    private AxisDirection physicalDirection => SliverLibrary.applyGrowthDirectionToAxisDirection(
        constraints.axisDirection, constraints.growthDirection);

    private RRect computeShape()
    {
        var shape = buildShape(getMaxPaintRect());
        if (clipOverlap == ClipOverlapBehavior.none) return shape;
        bool vertical = constraints.axis == Axis.vertical;
        double extent = vertical ? shape.height : shape.width;
        if (clipOverlap == ClipOverlapBehavior.preserveShape)
            extent -= vertical ? Math.Max(shape.tlRadiusY, shape.trRadiusY) + Math.Max(shape.blRadiusY, shape.brRadiusY)
                               : Math.Max(shape.tlRadiusX, shape.blRadiusX) + Math.Max(shape.trRadiusX, shape.brRadiusX);
        double flexible = Math.Max(0, extent - geometry!.maxScrollObstructionExtent);
        double origin = Math.Clamp(flexible - constraints.scrollOffset, -Math.Min(flexible, constraints.scrollOffset),
                                   Math.Max(0, constraints.overlap));
        var bounds = shape.outerRect;
        bounds = physicalDirection switch
        {
            AxisDirection.down => bounds with { top = Math.Max(bounds.top, origin) },
            AxisDirection.up => bounds with { bottom = Math.Min(bounds.bottom, geometry.paintExtent - origin) },
            AxisDirection.right => bounds with { left = Math.Max(bounds.left, origin) },
            _ => bounds with { right = Math.Min(bounds.right, geometry.paintExtent - origin) }
        };
        return shape with { outerRect = bounds };
    }

    private RRect shape => _shape ??= computeShape().scaleRadii();
    public override Rect? describeApproximatePaintClip(RenderObject child) =>
        clipBehavior == Clip.none ? null : shape.outerRect;

    public override bool hitTest(SliverHitTestResult result, double mainAxisPosition, double crossAxisPosition)
    {
        if (clipBehavior != Clip.none)
        {
            var point = physicalDirection switch
            {
                AxisDirection.down => new Offset(crossAxisPosition, mainAxisPosition),
                AxisDirection.up => new Offset(crossAxisPosition, geometry!.paintExtent - mainAxisPosition),
                AxisDirection.right => new Offset(mainAxisPosition, crossAxisPosition),
                _ => new Offset(geometry!.paintExtent - mainAxisPosition, crossAxisPosition)
            };
            if (!shape.contains(point)) return false;
        }
        return base.hitTest(result, mainAxisPosition, crossAxisPosition);
    }

    public override void paint(PaintingContext context, Offset offset)
    {
        if (child?.geometry?.visible != true) { layer = null; return; }
        if (clipBehavior == Clip.none) { layer = null; base.paint(context, offset); return; }
        layer = shape.outerRect.isEmpty ? null : paintShape(context, offset, shape);
    }

    protected void paintSliver(PaintingContext context, Offset offset) => base.paint(context, offset);
}

public sealed class RenderSliverClipRect(CustomClipper<Rect>? clipper = null, Clip clipBehavior = Clip.hardEdge,
    ClipOverlapBehavior clipOverlap = ClipOverlapBehavior.followEdge)
    : RenderSliverCustomClip<Rect>(clipper, clipBehavior, clipOverlap)
{
    protected override RRect buildShape(Rect bounds) =>
        RRect.fromRectAndRadius(this.clipper?.getClip(bounds.size).shift(bounds.topLeft) ?? bounds, Radius.zero);

    protected override ContainerLayer? paintShape(PaintingContext context, Offset offset, RRect shape) =>
        context.pushClipRect(needsCompositing, offset, shape.outerRect, paintSliver, clipBehavior: this.clipBehavior, oldLayer: layer as ClipRectLayer);
}

public sealed class RenderSliverClipRRect : RenderSliverCustomClip<RRect>
{
    private BorderRadiusGeometry _radius;
    private TextDirection? _direction;
    public RenderSliverClipRRect(BorderRadiusGeometry? borderRadius = null, CustomClipper<RRect>? clipper = null,
        Clip clipBehavior = Clip.antiAlias, ClipOverlapBehavior clipOverlap = ClipOverlapBehavior.followEdge,
        TextDirection? textDirection = null) : base(clipper, clipBehavior, clipOverlap)
    {
        _radius = borderRadius ?? BorderRadius.zero;
        _direction = textDirection;
    }

    public BorderRadiusGeometry borderRadius
    {
        get => _radius;
        set { if (!Equals(value, _radius)) { _radius = value; invalidateClip(); } }
    }
    public TextDirection? textDirection
    {
        get => _direction;
        set { if (_direction != value) { _direction = value; invalidateClip(); } }
    }
    protected override RRect buildShape(Rect bounds) => clipper?.getClip(bounds.size).shift(bounds.topLeft)
        ?? borderRadius.resolve(textDirection).toRRect(bounds);

    protected override ContainerLayer? paintShape(PaintingContext context, Offset offset, RRect shape) =>
        context.pushClipRRect(needsCompositing, offset, shape.outerRect, shape, paintSliver, clipBehavior: clipBehavior, oldLayer: layer as ClipRRectLayer);
}
