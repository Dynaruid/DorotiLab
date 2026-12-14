namespace DorotiGemApp;

internal enum Quality { Low, Medium, High, Custom }

// What the two effects spend on each pixel. Samples are rays per pixel through
// the stone and Bounces how often each may reflect inside it. Caustics throw the
// light the stone gathers onto the paper; a soft shadow takes four more rays
// across the lamp; the colour split sends red, green and blue apart where light
// leaves the stone. The pages are flattened at PageScale times their size and
// laid over the arch in PageSteps steps.
internal readonly record struct Fidelity(int Samples, int Bounces, bool Caustics, bool SoftShadow, bool ColourSplit,
    int PageSteps, double PageScale)
{
    public static readonly int[] SampleChoices = [1, 2, 4], BounceChoices = [1, 2, 3, 4, 5, 6, 8], StepChoices = [2, 4, 6, 8];
    public static readonly double[] ScaleChoices = [1, 1.5, 2];

    // A coarse screen gets more rays a pixel and finer pages, since its pixels show.
    public static double DefaultPageScale(double dpr) => dpr < 1.5 ? 1.5 : 1;

    public static Fidelity Of(Quality preset, double dpr)
    {
        bool coarse = dpr < 1.5;
        double page = DefaultPageScale(dpr);
        return preset switch
        {
            Quality.Low => new(coarse ? 2 : 1, 2, false, true, true, 6, page),
            Quality.Medium => new(coarse ? 2 : 1, 3, true, true, true, 6, page),
            _ => new(coarse ? 4 : 2, 5, true, true, true, 6, page)
        };
    }
}
