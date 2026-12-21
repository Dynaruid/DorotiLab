using Doroti.Framework.Rendering;
using Doroti.Framework.Widgets;
using Doroti.Generated;
using Doroti.Ui;
using System.Numerics;
using Vector3 = System.Numerics.Vector3;
using Path = Doroti.Ui.Path;
using static System.Math;

namespace DorotiGemApp;

internal static class GemLayer
{
    public const double Side = 320;
    // How bright the studio is against the paper. At one, white paper lit by the studio alone would show as white.
    private const float Exposure = 1;

    public static Widget Effect(Stone s, double dpr)
    {
        var body = s.Body;
        var center = s.Center;
        var axes = s.Axes(center);
        var rise = s.View.Rise(center);
        // The square leans towards the shadow and up over the stone, the more so the taller it stands.
        double tall = body.Top;
        var middle = center + s.Beam*(.4*tall) + rise*(.36*tall);
        double left = Round((middle.dx - Side/2)*dpr)/dpr;
        double top = Round((middle.dy - Side/2)*dpr)/dpr;
        var p = s.Place;
        double edge = Min(Min(p.dx, s.View.W-p.dx), Min(p.dy, s.View.H-p.dy));
        double binding = Abs(s.View.Axis(p)-s.View.Leaf);
        // Past the cover the shadow lands on the desk; over the spine it dips into the fold.
        double drop = BookView.Thick*Clamp((10-edge)/24,0,1) + 6*Clamp(1-binding/30,0,1)*Clamp(edge/22,0,1);
        var f = s.Fidelity(dpr);
        double level = Cos(Stone.Elevation);
        // The cut's own axes as they lie now, and where its culet is.
        Vector3 x = body.Out(Vector3.UnitX), y = body.Out(Vector3.UnitY), z = body.Out(Vector3.UnitZ);
        var culet = new Vector3(0, 0, body.At.Z) - body.Out(body.Shape.Centre);
        var matter = Matter.Of(s.Mineral);
        // Turn the studio until most of its light comes from where the lamp stands.
        double turn = Studio.Turn(s.Beam);
        var data = new GemParameters
        {
            p_center_0 = (float)(center.dx-left), p_center_1 = (float)(center.dy-top),
            p_center_2 = (float)Side,
            p_axes_0 = (float)axes.X.dx, p_axes_1 = (float)axes.X.dy,
            p_axes_2 = (float)axes.Y.dx, p_axes_3 = (float)axes.Y.dy,
            p_rise_0 = (float)rise.dx, p_rise_1 = (float)rise.dy,
            p_shape_0 = (float)s.Half.dx, p_shape_1 = (float)s.Half.dy,
            p_shape_2 = (int)s.Cut, p_shape_3 = (float)dpr,
            p_glass_0 = (float)(.9*s.Refraction), p_glass_1 = (float)s.Dispersion, p_glass_2 = f.ColourSplit ? 1 : 0,
            p_glass_3 = (float)drop,
            p_dye_0 = matter.Dye.X, p_dye_1 = matter.Dye.Y, p_dye_2 = matter.Dye.Z,
            p_dye_3 = s.Mineral == Mineral.Crystal ? 0 : 1,
            p_light_0 = (float)(-s.Beam.dx*level), p_light_1 = (float)(-s.Beam.dy*level),
            p_light_2 = (float)Sin(Stone.Elevation), p_light_3 = 1,
            p_view_0 = f.Samples, p_view_1 = f.Bounces,
            p_view_2 = f.Caustics, p_view_3 = f.ShadowRays,
            p_right_0 = x.X, p_right_1 = x.Y, p_right_2 = x.Z, p_right_3 = culet.X,
            p_ahead_0 = y.X, p_ahead_1 = y.Y, p_ahead_2 = y.Z, p_ahead_3 = culet.Y,
            p_up_0 = z.X, p_up_1 = z.Y, p_up_2 = z.Z, p_up_3 = culet.Z,
            p_body_0 = matter.Milk, p_body_1 = matter.Fire, p_body_2 = matter.Sheen,
            p_studio_0 = (float)Cos(turn), p_studio_1 = (float)Sin(turn), p_studio_2 = Exposure,
            p_studio_3 = f.Studio ? 1 : 0
        };
        var parameters = data.Snapshot();
        if (f.Studio)
        {
            // The map is the last thing in the uniforms, too long to set field by field.
            var bytes = parameters.Bytes.ToArray();
            Studio.Texels.CopyTo(bytes, bytes.Length - Studio.Texels.Length);
            parameters = new GpuEffectParameters(bytes);
        }
        return new Positioned(left: left, top: top, width: Side, height: Side, child:
            new IgnorePointer(child: new GpuBackdropEffect(Effects.Gem, parameters: parameters, child: new SizedBox())));
    }
}

// The grab area, and the whole stone where the host cannot run the shader.
internal sealed class GemOutline(Stone s, bool fallback) : Illustration
{
    public override bool? hitTest(Offset position) => s.Hit(position);

    public override void paint(Canvas canvas, Size size)
    {
        if (!fallback) return;
        var body = s.Body;
        var center = s.Center;
        var axes = s.Axes(center);
        var rise = s.View.Rise(center);
        Offset Screen(Vector3 p) => center + axes.Map(new(p.X, p.Y)) + rise*p.Z;
        var corners = body.Shape.Corners.Select(p => body.Out(p) + new Vector3(0, 0, body.At.Z)).ToArray();

        // The shadow is the stone's outline thrown along the beam onto the paper.
        double reach = 1/Tan(Stone.Elevation);
        var cast = corners.Select(p => Screen(new(p.X + (float)(s.Beam.dx*reach*p.Z), p.Y + (float)(s.Beam.dy*reach*p.Z), 0)))
            .OrderBy(p => p.dx).ThenBy(p => p.dy).ToArray();
        var rim = new List<Offset>();
        for (int pass = 0; pass < 2; pass++)
        {
            int floor = rim.Count + 1;
            foreach (var p in pass == 0 ? cast : Enumerable.Reverse(cast))
            {
                while (rim.Count > floor && Turned(rim[^2], rim[^1], p) <= 0) rim.RemoveAt(rim.Count - 1);
                rim.Add(p);
            }
            rim.RemoveAt(rim.Count - 1);
        }
        canvas.drawPath(Outline([.. rim]), new Paint { color = new Color(0x4a120b07), maskFilter = MaskFilter.blur(BlurStyle.normal, 9) });

        // The facets turned to the reader, pale where they also face the lamp.
        uint color = Matter.Of(s.Mineral).Tint;
        bool smooth = body.Shape.Smooth;
        var lean = axes.Local(rise);
        var eye = Vector3.Normalize(new(-(float)lean.dx, -(float)lean.dy, 1));
        double level = Cos(Stone.Elevation);
        var lamp = new Vector3((float)(-s.Beam.dx*level), (float)(-s.Beam.dy*level), (float)Sin(Stone.Elevation));
        foreach (var (normal, ring) in body.Shape.Faces)
        {
            var n = body.Out(normal);
            if (Vector3.Dot(n, eye) <= 0) continue;
            var facet = Outline([.. ring.Select(i => Screen(corners[i]))]);
            uint alpha = (uint)Clamp(66 + 90*Vector3.Dot(n, lamp), 30, 156);
            canvas.drawPath(facet, Ink((alpha<<24)|color));
            if (!smooth) canvas.drawPath(facet, Ink(0x80ffffff,.8));
        }
    }

    private static double Turned(Offset a, Offset b, Offset c) => (b.dx-a.dx)*(c.dy-a.dy) - (b.dy-a.dy)*(c.dx-a.dx);
}
