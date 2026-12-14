using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Ui;
using Path = Doroti.Ui.Path;
using static System.Math;

namespace DorotiGemApp;

internal static class GemLayer
{
    public const double Side = 320;

    public static Widget Effect(Stone s, double dpr)
    {
        var axes = s.Axes(s.Center, s.Angle);
        var rise = s.View.Rise(s.Center);
        // The square leans towards the shadow and up over the crown.
        var middle = s.Center + s.Beam*22 + rise*20;
        double left = Round((middle.dx - Side/2)*dpr)/dpr;
        double top = Round((middle.dy - Side/2)*dpr)/dpr;
        var p = s.View.Paper(s.Center);
        double edge = Min(Min(p.dx, s.View.W-p.dx), Min(p.dy, s.View.H-p.dy));
        double binding = Abs(s.View.Axis(p)-s.View.Leaf);
        // Past the cover the shadow lands on the desk; over the spine it dips into the fold.
        double drop = BookView.Thick*Clamp((10-edge)/24,0,1) + 6*Clamp(1-binding/30,0,1)*Clamp(edge/22,0,1);
        bool coarse = dpr < 1.5;
        var (rays, bounces) = s.Quality switch
        {
            Quality.Low => (coarse ? 2 : 1, 2),
            Quality.Medium => (coarse ? 2 : 1, 3),
            _ => (coarse ? 4 : 2, 5)
        };
        double level = Cos(Stone.Elevation);
        var data = new GemParameters
        {
            p_center_0 = (float)(s.Center.dx-left), p_center_1 = (float)(s.Center.dy-top),
            p_center_2 = (float)Side, p_center_3 = (int)s.Quality,
            p_axes_0 = (float)axes.X.dx, p_axes_1 = (float)axes.X.dy,
            p_axes_2 = (float)axes.Y.dx, p_axes_3 = (float)axes.Y.dy,
            p_rise_0 = (float)rise.dx, p_rise_1 = (float)rise.dy,
            p_rise_2 = (float)Cos(s.Angle), p_rise_3 = (float)Sin(s.Angle),
            p_shape_0 = (float)s.Half.dx, p_shape_1 = (float)s.Half.dy,
            p_shape_2 = (int)s.Cut, p_shape_3 = (float)dpr,
            p_glass_0 = (float)(.9*s.Refraction), p_glass_1 = (float)s.Dispersion,
            p_glass_2 = (float)(7*s.Lift), p_glass_3 = (float)drop,
            p_dye_0 = s.Mineral switch { Mineral.Ruby => .0016f, Mineral.Sapphire => .060f, _ => 0 },
            p_dye_1 = s.Mineral switch { Mineral.Ruby => .038f, Mineral.Sapphire => .056f, _ => 0 },
            p_dye_2 = s.Mineral switch { Mineral.Ruby => .029f, Mineral.Sapphire => .0008f, _ => 0 },
            p_dye_3 = s.Mineral == Mineral.Crystal ? 0 : 1,
            p_light_0 = (float)(-s.Beam.dx*level), p_light_1 = (float)(-s.Beam.dy*level),
            p_light_2 = (float)Sin(Stone.Elevation), p_light_3 = 1,
            p_view_0 = rays, p_view_1 = bounces,
            p_view_2 = s.Quality == Quality.Low ? 0 : 1
        };
        return new Positioned(left: left, top: top, width: Side, height: Side, child:
            new IgnorePointer(child: new GpuBackdropEffect(Effects.Gem, parameters: data.Snapshot(), child: new SizedBox())));
    }
}

// The grab area, and the whole stone where the host cannot run the shader.
internal sealed class GemOutline(Stone s, bool fallback) : Illustration
{
    public override bool? hitTest(Offset position) => s.Hit(position);

    public override void paint(Canvas canvas, Size size)
    {
        if (!fallback) return;
        var axes = s.Axes(s.Center, s.Angle);
        var rise = s.View.Rise(s.Center);
        int count = s.Cut == Cut.Step ? 8 : 16;
        Offset[] corners = [new(1,.69),new(.69,1),new(-.69,1),new(-1,.69),
                new(-1,-.69),new(-.69,-1),new(.69,-1),new(1,-.69)];
        Offset Point(int i, double radius, double height)
        {
            double a = Tau * (i + .5) / count;
            var p = s.Cut == Cut.Step ? corners[i%8] : new Offset(Cos(a),Sin(a));
            return s.Center + rise*height + axes.Map(p.scale(s.Half.dx,s.Half.dy)*radius);
        }
        var shadow = new Path();
        for (int i = 0; i < count; i++)
        {
            var p = Point(i,.92,0) + s.Beam*22;
            if (i == 0) shadow.moveTo(p.dx,p.dy); else shadow.lineTo(p.dx,p.dy);
        }
        shadow.close();
        canvas.drawPath(shadow, new Paint { color = new Color(0x4a120b07), maskFilter = MaskFilter.blur(BlurStyle.normal, 9) });
        uint color = s.Mineral switch { Mineral.Ruby => 0xb01436, Mineral.Sapphire => 0x1c3f9e, _ => 0xdfe9ee };
        double table = s.Cut == Cut.Step ? .64 : .56;
        for (int i = 0; i < count; i++)
        {
            var a = Point(i,1,Stone.Girdle);
            var b = Point(i+1,1,Stone.Girdle);
            var c = Point(i+1,table,Stone.Girdle+14);
            var d = Point(i,table,Stone.Girdle+14);
            var facet = new Path();
            facet.moveTo(a.dx,a.dy);
            facet.lineTo(b.dx,b.dy);
            facet.lineTo(c.dx,c.dy);
            facet.lineTo(d.dx,d.dy);
            facet.close();
            // Facets turned towards the lamp are the pale ones.
            var outward = (a + b)*.5 - s.Top(s.Center);
            double facing = -(outward.dx*s.Beam.dx + outward.dy*s.Beam.dy)/Max(1,outward.distance);
            uint alpha = (uint)Clamp(74 + 62*facing,24,150);
            canvas.drawPath(facet, Ink((alpha<<24)|color));
            canvas.drawLine(a,b,Ink(0xd0ffffff,1.2));
            canvas.drawLine(a,d,Ink(0x70ffffff,.8));
            canvas.drawLine(d,c,Ink(0xb0ffffff,1));
        }
        var top = new Path();
        for (int i = 0; i < count; i++)
        {
            var p = Point(i,table,Stone.Girdle+14);
            if (i == 0) top.moveTo(p.dx,p.dy); else top.lineTo(p.dx,p.dy);
        }
        top.close();
        canvas.drawPath(top, Ink(0x30000000|color));
    }
}
