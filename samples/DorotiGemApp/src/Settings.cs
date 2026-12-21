using System.Globalization;

namespace DorotiGemApp;

// The graphics settings outlive the app in a small file of key=value lines,
// kept with the user's local application data. The browser has no such place,
// so there they last only as long as the page.
internal static class Settings
{
    private static readonly string? Location = Find();

    private static string? Find()
    {
        if (OperatingSystem.IsBrowser()) return null;
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return root.Length == 0 ? null : Path.Combine(root, "Doroti", "Lapidary", "graphics.txt");
    }

    // A file from an older build, or one edited by hand, falls back to the default.
    public static (Quality Quality, Fidelity Custom) Load()
    {
        var fallback = (Quality.Medium, Fidelity.Of(Quality.Medium, 1));
        try
        {
            if (Location == null || !File.Exists(Location)) return fallback;
            var values = File.ReadAllLines(Location).Select(line => line.Split('=', 2)).Where(p => p.Length == 2)
                .ToDictionary(p => p[0].Trim(), p => p[1].Trim());
            if (!Enum.TryParse(values.GetValueOrDefault("quality"), out Quality quality) || !Enum.IsDefined(quality))
                return fallback;
            if (quality != Quality.Custom) return (quality, fallback.Item2);
            int Count(string key, int[] choices) =>
                int.TryParse(values.GetValueOrDefault(key), CultureInfo.InvariantCulture, out int n) && choices.Contains(n)
                    ? n : throw new FormatException(key);
            bool Flag(string key) => bool.TryParse(values.GetValueOrDefault(key), out bool b) ? b : throw new FormatException(key);
            double scale = double.TryParse(values.GetValueOrDefault("pageScale"), CultureInfo.InvariantCulture, out double x)
                && Fidelity.ScaleChoices.Contains(x) ? x : throw new FormatException("pageScale");
            // The studio and the window came later: a file from before them keeps its other choices.
            bool studio = !values.ContainsKey("studio") || Flag("studio");
            bool window = !values.ContainsKey("window") || Flag("window");
            return (quality, new Fidelity(Flag("traced"), Count("samples", Fidelity.SampleChoices),
                Count("bounces", Fidelity.BounceChoices), Flag("colourSplit"), studio, window, Count("shadowRays", Fidelity.ShadowChoices),
                Count("caustics", Fidelity.CausticChoices), Flag("curved"), Count("pageSteps", Fidelity.StepChoices), scale));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            return fallback;
        }
    }

    public static void Save(Quality quality, Fidelity custom)
    {
        if (Location == null) return;
        var f = custom;
        string text = string.Join('\n',
            $"quality={quality}", $"traced={f.Traced}", $"samples={f.Samples}", $"bounces={f.Bounces}",
            $"colourSplit={f.ColourSplit}", $"studio={f.Studio}", $"window={f.Window}", $"shadowRays={f.ShadowRays}", $"caustics={f.Caustics}", $"curved={f.Curved}",
            $"pageSteps={f.PageSteps}", "pageScale=" + f.PageScale.ToString(CultureInfo.InvariantCulture)) + "\n";
        try
        {
            // Write beside it and move over, so a crash mid-write never leaves half a file.
            Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
            string temporary = Location + ".tmp";
            File.WriteAllText(temporary, text);
            File.Move(temporary, Location, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Settings that cannot be kept still apply for this run.
        }
    }
}
