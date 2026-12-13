using System.Numerics;
using Doroti.Framework.Rendering;
using Doroti.Framework.Services;
using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Ui;
using PointerEvent = Doroti.Framework.Gestures.PointerEvent;

namespace DorotiIceApp;

/// <summary>The window itself: the Vesper pass over the artwork, then the Ice pass over whatever
/// is on screen by then. Text and controls are siblings drawn after both.</summary>
internal sealed class IceOverlay(IceController ice, FocusNode focus, bool interactive) : StatelessWidget
{
    private static Vector2 Position(PointerEvent e) => new((float)e.localPosition.dx, (float)e.localPosition.dy);

    private static int Arrow(LogicalKeyboardKey key) =>
        key == LogicalKeyboardKey.arrowLeft ? 1 : key == LogicalKeyboardKey.arrowRight ? 2
        : key == LogicalKeyboardKey.arrowUp ? 4 : key == LogicalKeyboardKey.arrowDown ? 8 : 0;

    private KeyEventResult Key(FocusNode node, KeyEvent e)
    {
        if (Arrow(e.logicalKey) is var bit and not 0)
        {
            if (e is not KeyRepeatEvent) ice.Arrow(bit, e is KeyDownEvent);
            return KeyEventResult.handled;
        }
        if (e.logicalKey != LogicalKeyboardKey.enter && e.logicalKey != LogicalKeyboardKey.numpadEnter
            && e.logicalKey != LogicalKeyboardKey.space) return KeyEventResult.ignored;
        if (e is KeyDownEvent)
        {
            ice.MarkTapped();
            ice.ToggleLight();
        }
        return KeyEventResult.handled;
    }

    private Widget Scene()
    {
        var fill = new Size(double.PositiveInfinity, double.PositiveInfinity);
        if (ice.Supported)
            return new Stack(fit: StackFit.expand, children:
            [
                new GpuEffect(Effects.Vesper, controller: ice.Vesper,
                    child: new CustomPaint(size: fill, painter: new ForestPainter(ice.Layout))),
                new GpuBackdropEffect(Effects.Ice, controller: ice.Ice, enabled: ice.IceActive, child: new SizedBox())
            ]);
        // Without WGSL: the same composition from still layers, moved by the same view.
        return new Stack(fit: StackFit.expand, children:
        [
            new CustomPaint(size: fill, painter: new ForestPainter(ice.Layout, ice)),
            new CustomPaint(size: fill, painter: new LanternPainter(ice, LanternPainter.Layer.Ground)),
            new CustomPaint(size: fill, painter: new LanternPainter(ice, LanternPainter.Layer.Pool)),
            new CustomPaint(size: fill, painter: new LanternPainter(ice, LanternPainter.Layer.Lantern)),
            new CustomPaint(size: fill, painter: new LanternPainter(ice, LanternPainter.Layer.Flame)),
            new CustomPaint(size: fill, painter: new LanternPainter(ice, LanternPainter.Layer.Sill))
        ]);
    }

    public override Widget build(BuildContext context) => new Focus(
        focusNode: focus, autofocus: true, canRequestFocus: interactive, onKeyEvent: Key,
        onFocusChange: focused => { if (!focused) ice.ReleaseKeys(); },
        child: new Semantics(
            container: true, image: true, focusable: interactive,
            label: "Frosted window. A lantern stands on the sill outside, a forest and a frozen lake beyond.",
            value: ice.Lit ? "Lantern lit" : "Lantern out",
            hint: (ice.IceActive ? "Drag to clear the frost. " : "")
                + (ice.Reduced ? "" : "Hold, then move, or use the arrow keys, to look around. ")
                + "Tap the lantern, or press Enter or Space, to turn it " + (ice.Lit ? "off." : "on."),
            onTap: interactive ? ice.ToggleLight : null,
            child: new Listener(
                behavior: HitTestBehavior.opaque,
                onPointerDown: e => { if (interactive) { focus.requestFocus(); ice.Down(e.pointer, Position(e), e.timeStamp); } },
                onPointerMove: e => ice.Move(e.pointer, Position(e), e.timeStamp),
                onPointerUp: e => ice.Up(e.pointer, Position(e)),
                onPointerCancel: e => ice.Cancel(e.pointer),
                child: new RepaintBoundary(child: Scene()))));
}
