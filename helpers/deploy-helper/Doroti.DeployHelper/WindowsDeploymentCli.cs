using System.Reflection.PortableExecutable;

namespace Doroti.DeployHelper;

public sealed class WindowsDeploymentCli(string repositoryRoot, ICommandRunner runner, IUserInterface ui)
{
    private const string Rid = "win-x64";

    public async Task RunAsync(Options options, CancellationToken ct)
    {
        var isMaui = options.Platform == "windows-maui";
        options.ValidateForPlatform(isMaui ? "windows-maui" : "windows");
        var backend = isMaui ? "Windows MAUI" : "Windows App SDK";
        var profile = isMaui ? "CoreCLR JIT" : "Native AOT";
        string Project(SampleApp app) => isMaui ? app.WindowsMauiProject(repositoryRoot) : app.WindowsProject(repositoryRoot);
        if (options.List)
        {
            ui.WriteLine($"\n{backend} samples (.NET 10 / Release / {profile} / {Rid})");
            foreach (var item in SampleApp.For(isMaui ? "windows-maui" : "windows", backend)) ui.WriteLine($"  {item.Key}: {Project(item)}");
            return;
        }
        if (!OperatingSystem.IsWindows() && !options.DryRun)
            throw new DeployException($"{backend} publishing requires Windows.");

        var app = await new Selector(ui).SelectAsync("Sample app", SampleApp.For(isMaui ? "windows-maui" : "windows", backend, options.App), item => item.Folder, "--app / -App", ct,
            options.App, (item, value) => item.Key.Equals(value, StringComparison.OrdinalIgnoreCase));
        var project = Project(app);
        if (!File.Exists(project)) throw new DeployException($"{backend} project not found: {project}");

        var artifacts = Path.Combine(repositoryRoot, "Doroti", "artifacts",
            isMaui ? "windows-maui-jit-net10-release-x64" : "windows-aot-net10-release-x64");
        var publish = Path.Combine(artifacts, "publish", app.ArtifactSlug, Guid.NewGuid().ToString("N"));
        var executable = Path.Combine(publish, Path.GetFileNameWithoutExtension(project) + ".exe");
        var dotnet = Executables.Resolve(options.DotnetPath);
        string[] publishOptions = isMaui
            ? ["-p:PublishAot=false", "-p:PublishReadyToRun=false"]
            : ["-p:DorotiCompilationMode=NativeAot", "-p:DorotiBuildNativeFromSource=true"];
        var command = Command.DotnetBuild(dotnet,
            ["publish", project, "-c", "Release", "-r", Rid, "--self-contained", "--disable-build-servers", "-nr:false",
                "--artifacts-path", Path.Combine(artifacts, "build"), "-o", publish, .. publishOptions],
            Path.Combine(repositoryRoot, "Doroti"));

        ui.WriteLine($"\n{backend} / .NET 10 / Release / {profile} / {Rid}\nPublished executable: {executable}");
        if (options.DryRun)
        {
            ui.WriteLine("Dry run: " + command.Display);
            if (!options.NoLaunch) ui.WriteLine("After a successful publish, launch the EXE and wait for it to close.");
            return;
        }

        // Each backend shares its build cache across runs. Each launch uses its own publish directory.
        Directory.CreateDirectory(artifacts);
        using (AcquireBuildLock(artifacts))
            await runner.RunAsync(command, ct);
        ValidatePublish(executable, isMaui);
        ui.WriteLine($"{profile} publish complete: {executable}");
        if (options.NoLaunch) return;

        ui.WriteLine("Close the sample window to exit deploy-helper.");
        await runner.RunAsync(new(executable, [], publish, Capture: false, TimeoutSeconds: null, Environment: options.Environment), ct);
    }

    private static FileStream AcquireBuildLock(string artifacts)
    {
        try
        {
            return File.Open(Path.Combine(artifacts, "build.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33)
        {
            throw new DeployException("Another deploy-helper publish is using this Windows backend's build cache. Retry when it finishes.");
        }
    }

    private static void ValidatePublish(string executable, bool isMaui)
    {
        var publish = Path.GetDirectoryName(executable)!;
        if (!File.Exists(executable) || (!isMaui && !File.Exists(Path.Combine(publish, "doroti_windows_appsdk_host_v1.dll"))))
            throw new DeployException($"Publish did not produce the expected executable and Windows host in {publish}.");
        var hasManagedRunner = File.Exists(Path.ChangeExtension(executable, ".dll"));
        var hasCoreClr = File.Exists(Path.Combine(publish, "coreclr.dll"));
        var hasExpectedRuntime = isMaui ? hasManagedRunner && hasCoreClr : !hasManagedRunner && !hasCoreClr;
        try
        {
            using var pe = new PEReader(File.OpenRead(executable));
            if (pe.PEHeaders.CoffHeader.Machine == Machine.Amd64 && pe.PEHeaders.CorHeader is null && hasExpectedRuntime) return;
        }
        catch (BadImageFormatException) { }
        throw new DeployException(isMaui
            ? $"Published executable is not a self-contained win-x64 CoreCLR apphost: {executable}"
            : $"Published executable is not a win-x64 Native AOT image: {executable}");
    }
}
