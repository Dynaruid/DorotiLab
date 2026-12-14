namespace Doroti.DeployHelper;

public sealed record SampleApp(string Key, string Folder, string BundleId, string ArtifactSlug, string[]? Platforms = null)
{
    public string Project(string root) => Path.Combine(root, "samples", Folder, "ios", Folder + ".iOS.csproj");
    public string AndroidProject(string root) => Path.Combine(root, "samples", Folder, "android", Folder + ".Android.csproj");
    public string WebProject(string root) => Path.Combine(root, "samples", Folder, "web", Folder + ".Web.csproj");
    public string WindowsProject(string root) => Path.Combine(root, "samples", Folder, "windowsappsdk", Folder + ".WindowsAppSdk.csproj");
    public string WindowsMauiProject(string root) => Path.Combine(root, "samples", Folder, "windows", Folder + ".Windows.csproj");
    /// <summary>Platform keys as accepted by --platform; null means every platform.</summary>
    public bool Supports(string platform) => Platforms is null || Platforms.Contains(platform, StringComparer.OrdinalIgnoreCase);
    public static readonly SampleApp[] All =
    [
        new("Sample2", "DorotiCupertinoApp2", "dev.doroti.sample2", "sample2"),
        new("Testbed", "DorotiTestbedApp", "dev.doroti.testbed", "testbed"),
        new("Carousel", "DorotiCarouselApp", "dev.doroti.carousel", "carousel"),
        new("Gem", "DorotiGemApp", "dev.doroti.gem", "gem", ["android", "web", "windows"]),
    ];

    public static SampleApp[] For(string platform, string backend, string? requested = null)
    {
        var apps = All.Where(app => app.Supports(platform)).ToArray();
        var unsupported = requested is null ? null : All.FirstOrDefault(app =>
            app.Key.Equals(requested, StringComparison.OrdinalIgnoreCase) && !app.Supports(platform));
        if (unsupported is not null)
            throw new DeployException($"{unsupported.Key} has no {backend} runner. Available: {string.Join(", ", apps.Select(app => app.Key))}.");
        return apps;
    }
}

public record BuildPlan(Command Command, string Artifacts, string Sdk, string Mode, string Configuration, string Rid);

public sealed record AndroidTarget(string Serial, string State, string Name, string Kind)
{
    public string Label => $"[{Kind}] {Name} / {State} / {Serial}";
}
