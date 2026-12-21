namespace DorotiGemApp;

internal enum Quality { Low, Medium, High, Ultra, Custom }

// What the two effects spend on each pixel. Traced draws the stone with the ray
// tracer, not as flat facets. Samples are rays per pixel through the stone and
// Bounces how often each may reflect inside it. Caustics are the rays that throw
// the light the stone gathers onto the paper, none to turn them off; ShadowRays
// are the extra rays across the lamp that soften the shadow. The colour split
// sends red, green and blue apart where light leaves the stone. With Studio a
// photographed studio lights the desk and the book and shows in the stone;
// otherwise a lamp made up in the code does. Window lays the shadow of a window's
// bars across the desk and the pages. Curved pages are flattened at PageScale times their size and laid
// over the arch in PageSteps steps.
internal readonly record struct Fidelity(bool Traced, int Samples, int Bounces, bool ColourSplit, bool Studio,
    bool Window, int ShadowRays, int Caustics, bool Curved, int PageSteps, double PageScale)
{
    public static readonly int[] SampleChoices = [1, 2, 4], BounceChoices = [1, 2, 3, 4, 6, 8],
        ShadowChoices = [0, 2, 4, 8], CausticChoices = [0, 1, 3, 6], StepChoices = [2, 4, 6, 8];
    public static readonly double[] ScaleChoices = [1, 1.5, 2];

    // The page textures' cost is measured against this scale.
    public static double DefaultPageScale(double dpr) => dpr < 1.5 ? 1.5 : 1;

    // A coarse screen gets finer pages and more rays a pixel, since its pixels show. One ray
    // a pixel leaves the stone's outline and facets in steps, so only the lowest preset has it.
    public static Fidelity Of(Quality preset, double dpr)
    {
        bool coarse = dpr < 1.5;
        return preset switch
        {
            Quality.Low => new(true, 1, 2, false, true, true, 0, 0, true, 4, 1),
            Quality.Medium => new(true, coarse ? 4 : 2, 3, true, true, true, 4, 1, true, 4, 1),
            Quality.High => new(true, 4, 4, true, true, true, 4, 3, true, 6, coarse ? 1.5 : 1),
            _ => new(true, 4, 6, true, true, true, 8, 6, true, 8, coarse ? 2 : 1.5)
        };
    }
}
