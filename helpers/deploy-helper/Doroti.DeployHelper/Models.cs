namespace Doroti.DeployHelper;

public sealed record SampleApp(string Key, string Folder, string BundleId, string ArtifactSlug)
{
    public string Project(string root) => Path.Combine(root, "samples", Folder, "ios", Folder + ".iOS.csproj");
    public string AndroidProject(string root) => Path.Combine(root, "samples", Folder, "android", Folder + ".Android.csproj");
    public string WebProject(string root) => Path.Combine(root, "samples", Folder, "web", Folder + ".Web.csproj");
    public string WindowsProject(string root) => Path.Combine(root, "samples", Folder, "windowsappsdk", Folder + ".WindowsAppSdk.csproj");
    public string WindowsMauiProject(string root) => Path.Combine(root, "samples", Folder, "windows", Folder + ".Windows.csproj");
    public static readonly SampleApp[] All =
    [
        new("Sample2", "DorotiCupertinoApp2", "dev.doroti.sample2", "sample2"),
        new("Testbed", "DorotiTestbedApp", "dev.doroti.testbed", "testbed"),
        new("Carousel", "DorotiCarouselApp", "dev.doroti.carousel", "carousel"),
    ];
}

public record BuildPlan(Command Command, string Artifacts, string Sdk, string Mode, string Configuration, string Rid);

public sealed record AndroidTarget(string Serial, string State, string Name, string Kind)
{
    public string Label => $"[{Kind}] {Name} / {State} / {Serial}";
}
