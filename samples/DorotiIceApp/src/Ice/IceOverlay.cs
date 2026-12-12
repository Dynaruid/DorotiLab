using System.Numerics;
using PointerEvent = Doroti.Framework.Gestures.PointerEvent;
using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Ui;

namespace DorotiIceApp;

internal sealed class IceOverlay(IceController ice) : StatelessWidget
{
    private static Vector2 Position(PointerEvent e) => new((float)e.localPosition.dx, (float)e.localPosition.dy);

    public override Widget build(BuildContext context) => new Listener(
        behavior: HitTestBehavior.translucent,
        onPointerDown: e => ice.Down(e.pointer, Position(e)),
        onPointerMove: e => ice.Move(e.pointer, Position(e), e.kind == PointerDeviceKind.mouse),
        onPointerHover: e => { if (e.kind == PointerDeviceKind.mouse) ice.Move(e.pointer, Position(e), true); },
        onPointerUp: e => ice.Up(e.pointer),
        onPointerCancel: e => ice.Up(e.pointer),
        child: new GpuBackdropEffect(Effects.Ice, controller: ice.Effect, enabled: ice.Active, child: new SizedBox()));
}
