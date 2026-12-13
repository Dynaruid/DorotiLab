using System.Numerics;

namespace DorotiIceApp;

/// <summary>One composition for the artwork, both shaders and hit testing. Lantern units
/// are measured from the wick tip, y down; the shader's shapes use the same numbers.</summary>
internal readonly record struct SceneLayout(Vector2 Size, float Unit, Vector2 Wick, float Travel)
{
    /// <summary>Artwork painted beyond every edge for parallax and refraction, in logical pixels.</summary>
    public const float Margin = 96;
    /// <summary>The tank stands this far below the wick.</summary>
    public const float Base = 1.5f;
    private const float TubeAtShore = 1.0175f, TubeRadius = .075f;

    public static SceneLayout For(double width, double height)
    {
        float w = Math.Max(1, (float)width), h = Math.Max(1, (float)height);
        bool wide = w >= h;
        // Portrait fixes the room beside the left tube first, then sizes the lantern to fit.
        float unit = wide ? MathF.Min(.24f * h, .2f * w) : MathF.Min(.2f * h, .3f * w);
        var wick = wide ? new Vector2(.62f * w, .54f * h) : new Vector2(.56f * w, .6f * h);
        return new(new(w, h), unit, wick, Math.Clamp(MathF.Min(w, h) / 560, .55f, 1));
    }

    // Travel of each layer at full view. Narrow windows shorten all three together.
    public float FarShift => 32 * Travel;
    public float LanternShift => 12 * Travel;
    public float SillShift => 4 * Travel;
    public float Shore => Wick.Y + .13f * Unit;
    /// <summary>The bright end of the moonlight sits just inside the left tube at the centre view,
    /// well within the 20-pixel relative travel of the far layer.</summary>
    public float MoonEnd => Wick.X + (TubeRadius - TubeAtShore) * Unit - 3 * Travel;

    public Vector2 Shift(Vector2 view, float travel) => new(view.X * travel, view.Y * .5f * travel);
    public Vector2 ProjectedWick(Vector2 view) => Wick + Shift(view, LanternShift);

    /// <summary>Tap target, moved by the same transform the shader applies to the lantern.</summary>
    public bool HitsLantern(Vector2 point, Vector2 view)
    {
        var l = (point - ProjectedWick(view)) / Unit;
        return MathF.Abs(l.X) <= 1.14f && l.Y is >= -1.66f and <= Base;
    }
}
