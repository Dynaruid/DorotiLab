using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Doroti.DeployHelper;

if (args is ["--publish-error-fixture"])
{
    Console.WriteLine("MSBuild fixture error on stdout.");
    Console.Error.WriteLine("Native compiler fixture detail on stderr.");
    return 7;
}

using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(20));
var ct = deadline.Token;
var currentDirectory = Directory.GetCurrentDirectory();
var repository = Directory.Exists(Path.Combine(currentDirectory, "samples"))
    ? currentDirectory
    : Path.GetFullPath("../..", currentDirectory);
var root = Path.Combine(repository, "Doroti", "artifacts", "deploy-helper-tests", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var sdkRoot = Path.Combine(root, "sdk with spaces");
foreach (var sdk in new[] { "10.0.403", "11.0.100" })
{
    Directory.CreateDirectory(Path.Combine(sdkRoot, sdk));
    File.WriteAllText(Path.Combine(sdkRoot, sdk, "dotnet.dll"), "SDK fixture");
}
var sdkOutput = $"10.0.403 [{sdkRoot}]\n11.0.100 [{sdkRoot}]\n11.0.200-preview.1 [{sdkRoot}]\n12.0.100 [{sdkRoot}]";
var dotnet = Environment.ProcessPath!;
var checks = new List<(string Name, Func<Task> Run)>();
void Test(string name, Func<Task> run) => checks.Add((name, run));
void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
Options WebOptions(int version = 10, string? mode = null) => new()
{
    Platform = "web", App = "Carousel", DotnetVersion = version, Mode = mode, DotnetPath = dotnet, NoLaunch = true,
};
var carousel = SampleApp.All.Single(app => app.Key == "Carousel");

Test("iOS defaults to stable .NET 11 CoreCLR on Simulator and retains explicit .NET 10", async () =>
{
    var cli = new IosDeploymentCli(repository, new MobileBuildRunner(repository), new TestUi());
    var simulator = new IosTarget("simulator", "iPhone", "test-udid", "test-udid", "Shutdown", "27.2");
    var plan = await cli.BuildPlanAsync(new Options(), carousel, simulator, null, null, dotnet, ct);
    Require(plan.Sdk == "11.0.100" && plan.Mode == "CoreClr" && plan.Configuration == "Debug" &&
        plan.Command.WorkingDirectory == Path.GetDirectoryName(carousel.Project(repository)) &&
        plan.Command.Arguments.Contains("-p:DorotiIosTargetFramework=net11.0-ios") &&
        plan.Command.Arguments.Contains("-p:PublishAot=false"), "iOS Simulator did not select its stable .NET 11 profile.");

    var legacy = await cli.BuildPlanAsync(Options.Parse(["--dotnet-version", "10"]), carousel, simulator, null, null, dotnet, ct);
    Require(legacy.Sdk == "10.0.403" && legacy.Mode == "Mono" && legacy.Command.WorkingDirectory == Path.Combine(repository, "Doroti") &&
        legacy.Command.Arguments.Contains("-p:DorotiIosTargetFramework=net10.0-ios") &&
        legacy.Command.Environment?["DOTNET_HOST_PATH"] == dotnet &&
        legacy.Command.UnsetEnvironment?.SequenceEqual(["MSBUILD_EXE_PATH", "MSBuildExtensionsPath", "MSBuildSDKsPath"]) == true,
        "Explicit .NET 10 iOS selection or isolation from the helper SDK was lost.");

    var device = simulator with { Kind = "device" };
    var identity = new Identity("test-key", "Development");
    var profile = new ProvisionProfile("test-profile", new() { ["UUID"] = "test-uuid" });
    var release = await cli.BuildPlanAsync(new Options(), carousel, device, identity, profile, dotnet, ct);
    Require(release.Sdk == "11.0.100" && release.Mode == "NativeAot" && release.Configuration == "Release" &&
        release.Command.Arguments[0] == "publish" && release.Command.Arguments.Contains("-p:CodesignProvision=test-uuid"),
        "Default iOS device build did not select .NET 11 NativeAOT and signing.");
});

Test("Carousel Android build uses the selected SDK without inheriting the helper's MSBuild paths", async () =>
{
    var cli = new AndroidDeploymentCli(repository, new MobileBuildRunner(repository), new TestUi());
    var options = Options.Parse(["--platform", "android", "--app", "Carousel"]);
    var plan = await cli.BuildPlanAsync(options, carousel, "android-arm64", dotnet, ct);

    Require(plan.Sdk == "10.0.403" && plan.Command.WorkingDirectory == Path.Combine(repository, "Doroti") &&
        plan.Command.Arguments.Contains(carousel.AndroidProject(repository)) &&
        plan.Command.Arguments.Contains("-p:DorotiAndroidTargetFramework=net10.0-android"), "The default Android SDK or project was lost.");
    Require(plan.Command.Environment?["DOTNET_HOST_PATH"] == dotnet &&
        plan.Command.UnsetEnvironment?.SequenceEqual(["MSBUILD_EXE_PATH", "MSBuildExtensionsPath", "MSBuildSDKsPath"]) == true,
        "Android build can inherit MSBuild paths from a different SDK.");
    Require(!plan.Command.Capture && plan.Command.CaptureFailureOutput, "Android build must stream output and retain failure diagnostics.");
});

Test("Android can use SDK 11 for the default .NET 10 Mono profile", async () =>
{
    var cli = new AndroidDeploymentCli(repository, new MobileBuildRunner(repository, "11.0.100"), new TestUi());
    var plan = await cli.BuildPlanAsync(new Options { Configuration = "Debug" }, carousel, "android-arm64", dotnet, ct);
    Require(plan.Sdk == "11.0.100" && plan.Mode == "Mono", "Selecting SDK 11 changed the default runtime mode.");
    Require(plan.Command.Arguments.Contains("-p:DorotiAndroidTargetFramework=net10.0-android"), "Selecting SDK 11 changed the default target framework.");
});

Test("Web CLI and mobile options stay separate", () =>
{
    var parsed = Options.Parse(["--platform", "web", "--app", "Carousel", "--dotnet-version", "11", "--mode", "MonoAot", "--web-action", "tunnel", "--web-execution-mode", "compatible", "--port", "5192"]);
    parsed.ValidateForPlatform("web");
    Require(parsed.Port == 5192 && parsed.WebExecutionMode == "compatible" && parsed.WebAction == "tunnel", "Web options were lost.");
    foreach (var args in new[]
    {
        new[] { "--platform", "web", "--mode", "NativeAot" },
        new[] { "--platform", "web", "--mode", "MonoAot", "--configuration", "Debug" },
        new[] { "--platform", "web", "--device", "mobile" },
        new[] { "--platform", "android", "--port", "5192" },
        new[] { "--platform", "android", "--web-action", "build" },
        new[] { "--platform", "ios", "--web-execution-mode", "compatible" },
        new[] { "--platform", "ios", "--mode", "Mono" },
        new[] { "--platform", "ios", "--dotnet-version", "10", "--mode", "CoreClr" },
        new[] { "--platform", "web", "--port", "65536" },
    })
    {
        try
        {
            var invalid = Options.Parse(args);
            invalid.ValidateForPlatform(invalid.Platform!);
            throw new Exception("Invalid platform options were accepted: " + string.Join(' ', args));
        }
        catch (DeployException) { }
    }
    foreach (var platform in new[] { "ios", "android" }) new Options().ValidateForPlatform(platform);
    return Task.CompletedTask;
});

Test("Windows dry run resolves all sample runners and requests Native AOT publish", async () =>
{
    foreach (var app in SampleApp.All)
    {
        var options = Options.Parse(["--platform", "windows", "--app", app.Key, "--dry-run", "--dotnet-path", dotnet]);
        var runner = new FakeRunner("");
        var ui = new TestUi();
        await new WindowsDeploymentCli(repository, runner, ui).RunAsync(options, ct);
        var plan = ui.Lines.Single(line => line.StartsWith("Dry run:", StringComparison.Ordinal));
        Require(plan.Contains(app.WindowsProject(repository), StringComparison.Ordinal) &&
            plan.Contains(" publish ", StringComparison.Ordinal) && plan.Contains("-c Release -r win-x64", StringComparison.Ordinal) &&
            plan.Contains("-p:DorotiCompilationMode=NativeAot", StringComparison.Ordinal) && runner.Publishes == 0,
            $"Unexpected Windows publish plan for {app.Key}.");
    }
});

Test("Windows MAUI lists all sample runners and plans the Carousel publish", async () =>
{
    var options = Options.Parse(["--platform", "windows-maui", "--list"]);
    var runner = new FakeRunner("");
    var inventory = new TestUi();
    await new WindowsDeploymentCli(repository, runner, inventory).RunAsync(options, ct);
    Require(inventory.Lines[0].Contains("Windows MAUI", StringComparison.Ordinal) &&
        inventory.Lines.Skip(1).SequenceEqual(SampleApp.All.Where(app => app.Key != "Gem")
            .Select(app => $"  {app.Key}: {app.WindowsMauiProject(repository)}")), "Unexpected Windows MAUI inventory.");

    options.List = false;
    options.DryRun = true;
    options.DotnetPath = dotnet;
    var ui = new ScriptedUi("3");
    await new WindowsDeploymentCli(repository, runner, ui).RunAsync(options, ct);
    var plan = ui.Lines.Single(line => line.StartsWith("Dry run:", StringComparison.Ordinal));
    Require(ui.ReadCount == 1 && plan.Contains(carousel.WindowsMauiProject(repository), StringComparison.Ordinal) &&
        plan.Contains("-p:PublishAot=false", StringComparison.Ordinal) &&
        plan.Contains("-p:PublishReadyToRun=false", StringComparison.Ordinal) &&
        plan.Contains("windows-maui-jit-net10-release-x64", StringComparison.Ordinal) && runner.Publishes == 0,
        "Unexpected Windows MAUI publish plan.");
});

Test("Gem is offered only where it has a runner project", async () =>
{
    var gem = SampleApp.All.Single(app => app.Key == "Gem");
    foreach (var platform in new[] { "ios", "android", "web", "windows", "windows-maui" })
        Require(SampleApp.For(platform, platform).Contains(gem) == File.Exists(platform switch
        {
            "ios" => gem.Project(repository),
            "android" => gem.AndroidProject(repository),
            "web" => gem.WebProject(repository),
            "windows" => gem.WindowsProject(repository),
            _ => gem.WindowsMauiProject(repository),
        }), $"Gem availability on {platform} does not match its runner project.");
    try
    {
        await new WindowsDeploymentCli(repository, new FakeRunner(""), new TestUi()).RunAsync(
            Options.Parse(["--platform", "windows-maui", "--app", "Gem", "--dry-run", "--dotnet-path", dotnet]), ct);
        throw new Exception("Gem without a Windows MAUI project was accepted.");
    }
    catch (DeployException error) when (error.Message.StartsWith("Gem has no Windows MAUI runner", StringComparison.Ordinal)) { }
});

Test("Windows backends reject mobile, Web and incompatible build options", () =>
{
    foreach (var (platform, mode, otherMode) in new[]
    {
        ("windows", "NativeAot", "CoreClrJit"),
        ("windows-maui", "CoreClrJit", "NativeAot"),
    })
    {
        Options.Parse(["--platform", platform, "--mode", mode]).ValidateForPlatform(platform);
        foreach (var arguments in new[]
        {
            new[] { "--target", "device" }, new[] { "--port", "5192" }, new[] { "--dotnet-version", "11" },
            new[] { "--mode", "CoreClrR2R" }, new[] { "--mode", otherMode }, new[] { "--configuration", "Debug" },
        })
        {
            try
            {
                Options.Parse(arguments).ValidateForPlatform(platform);
                throw new Exception($"Invalid options were accepted for {platform}: " + string.Join(' ', arguments));
            }
            catch (DeployException) { }
        }
    }
    return Task.CompletedTask;
});

if (OperatingSystem.IsWindows())
{
    Test("Windows rejects an apphost with a managed runner before launch", async () =>
    {
        var project = carousel.WindowsProject(root);
        Directory.CreateDirectory(Path.GetDirectoryName(project)!);
        File.WriteAllText(project, "project fixture");
        var runner = new FakeRunner("")
        {
            OnPublish = command =>
            {
                Require(command.WorkingDirectory == Path.Combine(root, "Doroti") &&
                    command.Environment?["DOTNET_HOST_PATH"] == dotnet &&
                    command.UnsetEnvironment?.SequenceEqual(["MSBUILD_EXE_PATH", "MSBuildExtensionsPath", "MSBuildSDKsPath"]) == true,
                    "Windows publish must resolve the Doroti SDK without the helper's MSBuild paths.");
                var publish = command.Arguments.SkipWhile(argument => argument != "-o").Skip(1).First();
                Directory.CreateDirectory(publish);
                var runnerName = Path.GetFileNameWithoutExtension(project);
                File.Copy(dotnet, Path.Combine(publish, runnerName + ".exe"));
                File.WriteAllText(Path.Combine(publish, runnerName + ".dll"), "managed entry fixture");
                File.WriteAllText(Path.Combine(publish, "doroti_windows_appsdk_host_v1.dll"), "native host fixture");
            },
        };
        try
        {
            await new WindowsDeploymentCli(root, runner, new TestUi()).RunAsync(new() { App = "Carousel", DotnetPath = dotnet }, ct);
            throw new Exception("The Windows apphost was accepted as Native AOT.");
        }
        catch (DeployException error)
        {
            Require(runner.Publishes == 1 && error.Message.Contains("not a win-x64 Native AOT image", StringComparison.Ordinal),
                "Unexpected Windows publish validation result.");
        }
    });
}

Test("SDK discovery excludes previews and unsupported majors", () =>
{
    var sdks = WebDeploymentCli.ParseSdks(sdkOutput + $"\n11.0.101 [{sdkRoot}]");
    Require(sdks.Count == 3 && sdks[0].Version == "11.0.101" && sdks[2].Version == "10.0.403", "SDK ordering/filtering failed.");
    Require(sdks[0].EntryPoint.Contains("sdk with spaces", StringComparison.Ordinal), "SDK path was split.");
    return Task.CompletedTask;
});

Test("Interactive Web choices reach the publish command", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel"]);
    var ui = new ScriptedUi("2", "1", "2", "3");
    var cli = new WebDeploymentCli(root, new FakeRunner(sdkOutput), ui, new FakeServer());
    var plan = await cli.BuildPlanAsync(options, carousel, dotnet, ct);
    Require(ui.ReadCount == 4, "Expected SDK, configuration, compilation and execution menus.");
    Require(plan.DotnetVersion == 11 && plan.Configuration == "Release" && plan.Mode == "Mono" && plan.ExecutionMode == "auto", "Menu selections were replaced by defaults.");
    Require(plan.Command.Arguments.Contains("-p:DorotiWebTargetFramework=net11.0") &&
        plan.Command.Arguments.Contains("-p:RunAOTCompilation=false") &&
        plan.Command.Arguments.Contains("-p:DorotiWebExecutionMode=auto"), "Selected values did not reach publish.");
});

Test("Explicit .NET 10 and AOT skip their menus and constrain configuration", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel", "--dotnet-version", "10", "--mode", "MonoAot"]);
    var ui = new ScriptedUi("2");
    var plan = await new WebDeploymentCli(root, new FakeRunner(sdkOutput), ui, new FakeServer()).BuildPlanAsync(options, carousel, dotnet, ct);
    Require(options.DotnetVersionSpecified && ui.ReadCount == 1, "Explicit default-valued options were treated as missing.");
    Require(plan.DotnetVersion == 10 && plan.Configuration == "Release" && plan.Mode == "MonoAot" && plan.ExecutionMode == "compatible", "Explicit options or the remaining menu selection changed.");
    Require(!ui.Lines.Any(line => line.Contains("Debug (non-AOT publish)", StringComparison.Ordinal)), "AOT was offered an invalid Debug configuration.");
});

Test("Interactive Debug publish only offers non-AOT", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel"]);
    var ui = new ScriptedUi("1", "2", "2");
    var plan = await new WebDeploymentCli(root, new FakeRunner(sdkOutput), ui, new FakeServer()).BuildPlanAsync(options, carousel, dotnet, ct);
    Require(ui.ReadCount == 3 && plan.DotnetVersion == 10 && plan.Configuration == "Debug" && plan.Mode == "Mono" && plan.ExecutionMode == "compatible", "Debug selection did not constrain compilation.");
    Require(!ui.Lines.Any(line => line.Contains("Mono WASM AOT", StringComparison.Ordinal)), "Debug offered AOT.");
    Require(plan.Command.Arguments.Contains("publish") && plan.Command.Arguments.Contains("-p:RunAOTCompilation=false"), "Debug opened development mode instead of publishing.");
});

Test("Fully specified Web options never ask build questions", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel", "--dotnet-version", "11", "--configuration", "Release", "--mode", "MonoAot", "--web-execution-mode", "threaded"]);
    var ui = new ScriptedUi();
    var plan = await new WebDeploymentCli(root, new FakeRunner(sdkOutput), ui, new FakeServer()).BuildPlanAsync(options, carousel, dotnet, ct);
    Require(ui.ReadCount == 0 && plan.DotnetVersion == 11 && plan.Mode == "MonoAot" && plan.ExecutionMode == "threaded", "Explicit options opened menus or changed values.");
});

Test("Redirected input preserves omitted Web defaults", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel"]);
    var plan = await new WebDeploymentCli(root, new FakeRunner(sdkOutput), new TestUi(), new FakeServer()).BuildPlanAsync(options, carousel, dotnet, ct);
    Require(!options.DotnetVersionSpecified && plan.DotnetVersion == 10 && plan.Configuration == "Release" && plan.Mode == "MonoAot" && plan.ExecutionMode == "threaded", "Noninteractive defaults changed or requested input.");
});

Test("Interactive Web defaults use the .NET 11 SDK for .NET 10 when needed", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel"]);
    var ui = new ScriptedUi("", "", "", "");
    var available = $"11.0.100 [{sdkRoot}]\n12.0.100 [{sdkRoot}]\n10.0.500-preview.1 [{sdkRoot}]";
    var plan = await new WebDeploymentCli(root, new FakeRunner(available), ui, new FakeServer()).BuildPlanAsync(options, carousel, dotnet, ct);
    Require(plan.Sdk == "11.0.100" && plan.DotnetVersion == 10 && ui.ReadCount == 4, "Enter must select the .NET 10 target with the supported stable SDK.");
    Require(plan.Command.Arguments.Contains("-p:DorotiWebTargetFramework=net10.0"), "The SDK fallback changed the target framework.");
    Require(!plan.Command.Arguments.Contains("-p:DorotiWebQualificationProbe=true"), "A .NET 10 build opted into .NET 11 runtime qualification.");
});

Test("Noninteractive Web builds keep the .NET 10 target with only SDK 11", async () =>
{
    var cli = new WebDeploymentCli(root, new FakeRunner($"11.0.100 [{sdkRoot}]"), new TestUi(), new FakeServer());
    foreach (var options in new[] { new Options(), WebOptions(10) })
    {
        var plan = await cli.BuildPlanAsync(options, carousel, dotnet, ct);
        Require(plan.Sdk == "11.0.100" && plan.DotnetVersion == 10, "The .NET 10 target should build with SDK 11.");
    }
});

Test("Cancelling a Web build menu never publishes or starts a server", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel", "--web-action", "localhost"]);
    options.DotnetPath = dotnet;
    var runner = new FakeRunner(sdkOutput);
    var server = new FakeServer();
    try
    {
        await new WebDeploymentCli(root, runner, new ScriptedUi("q"), server).RunAsync(options, ct);
        throw new Exception("Menu cancellation was ignored.");
    }
    catch (OperationCanceledException) { }
    Require(runner.Publishes == 0 && server.Calls == 0, "Menu cancellation started publish or preview.");
});

Test("Enter accepts the recommended Release AOT defaults", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel"]);
    var ui = new ScriptedUi("", "", "", "");
    var plan = await new WebDeploymentCli(root, new FakeRunner(sdkOutput), ui, new FakeServer()).BuildPlanAsync(options, carousel, dotnet, ct);
    Require(ui.ReadCount == 4 && plan.DotnetVersion == 10 && plan.Configuration == "Release" && plan.Mode == "MonoAot" && plan.ExecutionMode == "threaded", "Enter did not select the documented Web defaults.");
    Require(plan.Command.Arguments.Contains("-p:RunAOTCompilation=true") && ui.Lines.Contains("  1. AOT (Mono WASM AOT; longer publish) (default)"), "AOT was not marked or applied as the default.");
});

Test("Explicit non-AOT survives accepting other Web defaults", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel", "--dotnet-version", "11", "--mode", "Mono"]);
    var ui = new ScriptedUi("", "");
    var plan = await new WebDeploymentCli(root, new FakeRunner(sdkOutput), ui, new FakeServer()).BuildPlanAsync(options, carousel, dotnet, ct);
    Require(ui.ReadCount == 2 && plan.DotnetVersion == 11 && plan.Configuration == "Release" && plan.Mode == "Mono" && plan.ExecutionMode == "threaded", "Defaults overrode explicit non-AOT or SDK selection.");
    Require(plan.Command.Arguments.Contains("-p:RunAOTCompilation=false"), "Non-AOT opt-in was lost.");
});

Test("End of input cancels instead of accepting a Web default", async () =>
{
    var options = Options.Parse(["--platform", "web", "--app", "Carousel"]);
    options.DotnetPath = dotnet;
    var runner = new FakeRunner(sdkOutput);
    var server = new FakeServer();
    try
    {
        await new WebDeploymentCli(root, runner, new ScriptedUi((string?)null), server).RunAsync(options, ct);
        throw new Exception("End of input accepted a default and continued.");
    }
    catch (OperationCanceledException) { }
    Require(runner.Publishes == 0 && server.Calls == 0, "End of input started publish or preview.");
});

Test("Selectors without a default still require a numbered choice", async () =>
{
    var ui = new ScriptedUi("", "2");
    var selected = await new Selector(ui).SelectAsync("Existing platform/device menu", new[] { "first", "second" }, value => value, "--device", ct);
    Require(selected == "second" && ui.ReadCount == 2, "Web defaults changed existing platform/device selection behavior.");
});

foreach (var version in new[] { 10, 11 })
foreach (var mode in new[] { "MonoAot", "Mono" })
{
    Test($"net{version} {mode} selects the real target and publish mode", async () =>
    {
        var runner = new FakeRunner(sdkOutput);
        var cli = new WebDeploymentCli(root, runner, new TestUi(), new FakeServer());
        var plan = await cli.BuildPlanAsync(WebOptions(version, mode), carousel, dotnet, ct);
        var args = plan.Command.Arguments;
        var sdkDirectory = Path.Combine(sdkRoot, version == 10 ? "10.0.403" : "11.0.100");
        Require(args[0] == Path.Combine(sdkDirectory, "dotnet.dll"), "SDK pin was used instead of the selected SDK.");
        var environment = plan.Command.Environment;
        Require(environment is not null && environment["DOTNET_HOST_PATH"] == dotnet &&
            environment["MSBUILD_EXE_PATH"] == Path.Combine(sdkDirectory, "MSBuild.dll") &&
            environment["MSBuildExtensionsPath"] == sdkDirectory &&
            environment["MSBuildSDKsPath"] == Path.Combine(sdkDirectory, "Sdks"), "Publish can inherit MSBuild paths from a different SDK.");
        Require(args.Contains("publish") && !args.Contains("run") && !args.Contains("watch"), "Preview must publish.");
        Require(args.Contains($"-p:DorotiWebTargetFramework=net{version}.0"), "SDK and runtime target were conflated.");
        Require(Guid.TryParseExact(plan.BuildId, "N", out _) && args.Contains("-p:DorotiWebBuildId=" + plan.BuildId), "Inner builds can generate different publish IDs.");
        Require(args.Contains($"-p:RunAOTCompilation={(mode == "MonoAot" ? "true" : "false")}"), "AOT choice was lost.");
        Require(args.Contains("-p:DorotiWebInterpretWidgetTree=false"), "Sample interpretation would hide the AOT comparison.");
        Require(args.Contains("-p:DorotiWebQualificationProbe=true") == (version == 11), "net11 qualification opt-in escaped its selection.");
        Require(plan.Command.TimeoutSeconds == 1200 && plan.Command.WorkingDirectory == root, "Publish is not bounded or independent of the caller directory.");
        Require(!plan.Command.Capture && plan.Command.CaptureFailureOutput, "Publish must stream output and retain failure diagnostics.");
        Require(plan.WebRoot.Contains($"-net{version}-release-threaded", StringComparison.Ordinal), "Runtime variants share publish output.");
    });
}

Test("Default Release uses AOT and Debug still publishes without AOT", async () =>
{
    var cli = new WebDeploymentCli(root, new FakeRunner(sdkOutput), new TestUi(), new FakeServer());
    var options = WebOptions();
    Require((await cli.BuildPlanAsync(options, carousel, dotnet, ct)).Mode == "MonoAot", "Release must default to AOT.");
    options.Configuration = "Debug";
    var debug = await cli.BuildPlanAsync(options, carousel, dotnet, ct);
    Require(debug.Mode == "Mono" && debug.Command.Arguments.Contains("publish"), "Debug switched into a development server.");
});

Test("Missing SDK fails before publish or serve", async () =>
{
    var runner = new FakeRunner($"10.0.403 [{sdkRoot}]");
    var server = new FakeServer();
    try
    {
        await new WebDeploymentCli(root, runner, new TestUi(), server).RunAsync(WebOptions(11), ct);
        throw new Exception("Missing SDK accepted.");
    }
    catch (DeployException) { }
    Require(runner.Publishes == 0 && server.Calls == 0, "Missing SDK started work.");
});

Test("Dry run never publishes, serves or opens a browser", async () =>
{
    var runner = new FakeRunner(sdkOutput);
    var server = new FakeServer();
    var options = WebOptions(11);
    options.DryRun = true;
    await new WebDeploymentCli(root, runner, new TestUi(), server).RunAsync(options, ct);
    Require(runner.Publishes == 0 && server.Calls == 0, "Dry run started publish/preview.");
});

Test("The Web deployment menu offers localhost, both tunnels and build only", async () =>
{
    foreach (var (answer, action) in new[] { ("", "localhost"), ("2", "tunnel"), ("3", "ngrok"), ("4", "build") })
    {
        var options = WebOptions(mode: "Mono");
        options.Configuration = "Release";
        options.WebExecutionMode = "threaded";
        options.DryRun = true;
        var ui = new ScriptedUi(answer);
        var runner = new FakeRunner(sdkOutput);
        var server = new FakeServer();
        await new WebDeploymentCli(root, runner, ui, server).RunAsync(options, ct);
        Require(ui.ReadCount == 1 && options.WebAction == action && runner.Publishes == 0 && server.Calls == 0,
            "The Web deployment choice was ignored or the dry run started work.");
    }
});

Test("Web build only validates a publish and exits before starting a server", async () =>
{
    var options = WebOptions(mode: "Mono");
    options.WebAction = "build";
    var runner = new FakeRunner(sdkOutput);
    var ui = new TestUi();
    var server = new FakeServer();
    var cli = new WebDeploymentCli(root, runner, ui, server);
    var plan = await cli.BuildPlanAsync(options, carousel, dotnet, ct);
    runner.OnPublish = command => WritePublish(plan with { BuildId = PublishBuildId(command) });
    await cli.RunAsync(options, ct);
    Require(runner.Publishes == 1 && server.Calls == 0 && ui.Lines.Contains($"Web publish complete: {plan.WebRoot}"),
        "Build only did not report its validated publish or started a local preview.");
});

Test("The Web tunnel owns the current validated publish until cancellation", async () =>
{
    var helper = Path.Combine(root, "helpers", "deploy-helper");
    Directory.CreateDirectory(Path.Combine(helper, "tunnel"));
    File.WriteAllText(Path.Combine(helper, "deploy-tunnel.ps1"), "# Command fixture");
    var options = WebOptions(mode: "MonoAot");
    options.App = "Testbed";
    options.WebAction = "tunnel";
    options.Port = 5192;
    var runner = new FakeRunner(sdkOutput);
    var server = new FakeServer();
    var cli = new WebDeploymentCli(root, runner, new TestUi(), server);
    var plan = await cli.BuildPlanAsync(options, SampleApp.All.Single(app => app.Key == options.App), dotnet, ct);
    Require(plan.Command.Arguments.Contains("-p:DorotiWebInterpretWidgetTree=true"), "Tunnel AOT can overflow the Safari worker stack.");
    var steps = new List<string>();
    runner.OnPublish = command =>
    {
        steps.Add("publish");
        WritePublish(plan with { BuildId = PublishBuildId(command) });
    };
    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    runner.OnTunnel = async (command, token) =>
    {
        var action = command.Arguments[3];
        steps.Add(action);
        if (action == "start")
        {
            Require(command.Arguments.Skip(4).SequenceEqual(["-CallerOwnsLock", "-SkipPublish", "-PublishRoot", plan.WebRoot, "-Port", "5192"]),
                "The tunnel command lost the publish root or preview settings.");
            Require(command.TimeoutSeconds is null, "A startup timeout also limits the live preview.");
            ready.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        }
        return "";
    };
    using var session = CancellationTokenSource.CreateLinkedTokenSource(ct);
    var serving = cli.RunAsync(options, session.Token);
    await Task.WhenAny(ready.Task, serving).WaitAsync(ct);
    if (serving.IsCompleted)
    {
        await serving;
        throw new Exception("The helper exited before the tunnel session ended.");
    }
    Require(steps.SequenceEqual(["stop", "publish", "start"]) && plan.WebRoot.Contains("-tunnel", StringComparison.Ordinal) && server.Calls == 0,
        "The tunnel did not replace its previous preview using its own publish output.");
    session.Cancel();
    try { await serving; throw new Exception("Tunnel cancellation was ignored."); }
    catch (OperationCanceledException) { }
    Require(steps.SequenceEqual(["stop", "publish", "start", "stop"]), "Cancellation did not clean up the tunnel.");

    steps.Clear();
    runner.OnPublish = _ => steps.Add("publish");
    try
    {
        await cli.RunAsync(options, ct);
        throw new Exception("The tunnel accepted an earlier publish generation.");
    }
    catch (DeployException) { }
    Require(steps.SequenceEqual(["stop", "publish"]), "The tunnel started with a stale publish.");

    steps.Clear();
    runner.OnPublish = command =>
    {
        steps.Add("publish");
        WritePublish(plan with { BuildId = PublishBuildId(command), InterpretWidgetTree = false });
    };
    try { await cli.RunAsync(options, ct); throw new Exception("The tunnel accepted the desktop AOT profile."); }
    catch (DeployException) { }
    Require(steps.SequenceEqual(["stop", "publish"]), "The tunnel served a mismatched widget AOT profile.");
});

Test("The ngrok tunnel asks for the token of its settings file before any work and names itself to the script", async () =>
{
    var helper = Path.Combine(root, "helpers", "deploy-helper");
    Directory.CreateDirectory(Path.Combine(helper, "tunnel"));
    File.WriteAllText(Path.Combine(helper, "deploy-tunnel.ps1"), "# Command fixture");
    var options = WebOptions(mode: "MonoAot");
    options.App = "Testbed";
    options.WebAction = "ngrok";
    var runner = new FakeRunner(sdkOutput);
    var cli = new WebDeploymentCli(root, runner, new TestUi(), new FakeServer());
    var plan = await cli.BuildPlanAsync(options, SampleApp.All.Single(app => app.Key == options.App), dotnet, ct);
    Require(plan.WebRoot.Contains("-tunnel", StringComparison.Ordinal) && plan.Command.Arguments.Contains("-p:DorotiWebInterpretWidgetTree=true"),
        "The ngrok tunnel does not share the publish of the Quick Tunnel.");
    var steps = new List<string>();
    runner.OnPublish = command =>
    {
        steps.Add("publish");
        WritePublish(plan with { BuildId = PublishBuildId(command) });
    };
    var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    runner.OnTunnel = async (command, token) =>
    {
        var action = command.Arguments[3];
        steps.Add(action);
        if (action == "start")
        {
            Require(command.Arguments.Skip(4).SequenceEqual(["-CallerOwnsLock", "-SkipPublish", "-PublishRoot", plan.WebRoot, "-Provider", "ngrok"]),
                "The tunnel command did not name ngrok.");
            ready.SetResult();
            await Task.Delay(Timeout.Infinite, token);
        }
        return "";
    };
    var token = Environment.GetEnvironmentVariable("NGROK_AUTHTOKEN");
    var settings = Path.Combine(helper, "tunnel", ".env");
    try
    {
        Environment.SetEnvironmentVariable("NGROK_AUTHTOKEN", null);
        // No settings file, then the unfilled copy of .env.example.
        foreach (var unfilled in new[] { null, "# The authtoken of your ngrok account\nNGROK_AUTHTOKEN=\n# DOROTI_PREVIEW_PORT=5089\n" })
        {
            if (unfilled is not null) File.WriteAllText(settings, unfilled);
            try { await cli.RunAsync(options, ct); throw new Exception("The ngrok tunnel started without a token."); }
            catch (DeployException error)
            {
                Require(error.Message.Contains("NGROK_AUTHTOKEN", StringComparison.Ordinal) && error.Message.Contains(".env.example", StringComparison.Ordinal),
                    "The missing token or its settings file was not named.");
            }
            Require(steps.Count == 0, "A missing token was found only after stopping or publishing.");
        }

        File.WriteAllText(settings, "NGROK_AUTHTOKEN=test-token\n");
        using var session = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var serving = cli.RunAsync(options, session.Token);
        await Task.WhenAny(ready.Task, serving).WaitAsync(ct);
        if (serving.IsCompleted) { await serving; throw new Exception("The helper exited before the ngrok session ended."); }
        session.Cancel();
        try { await serving; throw new Exception("Tunnel cancellation was ignored."); }
        catch (OperationCanceledException) { }
        Require(steps.SequenceEqual(["stop", "publish", "start", "stop"]), "The ngrok tunnel did not follow the tunnel sequence.");
    }
    finally
    {
        Environment.SetEnvironmentVariable("NGROK_AUTHTOKEN", token);
        File.Delete(settings);
    }
});

Test("Publish failure never serves an older output", async () =>
{
    var runner = new FakeRunner(sdkOutput);
    var server = new FakeServer();
    var cli = new WebDeploymentCli(root, runner, new TestUi(), server);
    var options = WebOptions();
    var plan = await cli.BuildPlanAsync(options, carousel, dotnet, ct);
    WritePublish(plan);
    runner.OnPublish = _ => throw new DeployException("Publish fixture failed.");
    try
    {
        await cli.RunAsync(options, ct);
        throw new Exception("Failed publish was accepted.");
    }
    catch (DeployException) { }
    Require(server.Calls == 0, "An old publish was served after failure.");
});

Test("Live publish failure preserves diagnostics from both output streams", async () =>
{
    var runner = new ProcessRunner(new TestUi());
    var command = new Command(Executables.Resolve("dotnet"), [typeof(TestUi).Assembly.Location, "--publish-error-fixture"],
        repository, Capture: false, TimeoutSeconds: 1200, CaptureFailureOutput: true);
    try
    {
        await runner.RunAsync(command, ct);
        throw new Exception("Failing command was accepted.");
    }
    catch (DeployException error)
    {
        Require(error.Message.Contains("exit 7", StringComparison.Ordinal) &&
            error.Message.Contains("MSBuild fixture error on stdout.", StringComparison.Ordinal) &&
            error.Message.Contains("Native compiler fixture detail on stderr.", StringComparison.Ordinal), "Diagnostics were lost from the publish error.");
    }
});

Test("Published runtime metadata must match the requested AOT/runtime", async () =>
{
    var cli = new WebDeploymentCli(root, new FakeRunner(sdkOutput), new TestUi(), new FakeServer());
    var plan = await cli.BuildPlanAsync(WebOptions(11), carousel, dotnet, ct);
    WritePublish(plan);
    WebDeploymentCli.ValidatePublish(plan);
    foreach (var changed in new[] { plan with { Mode = "Mono" }, plan with { DotnetVersion = 10 }, plan with { ExecutionMode = "compatible" }, plan with { Sdk = "11.0.999" }, plan with { BuildId = Guid.NewGuid().ToString("N") } })
    {
        try { WebDeploymentCli.ValidatePublish(changed); throw new Exception("Mismatched publish accepted."); }
        catch (DeployException) { }
    }
});

Test("Helper awaits the server and exits when the server completes", async () =>
{
    var runner = new FakeRunner(sdkOutput);
    var server = new FakeServer();
    var cli = new WebDeploymentCli(root, runner, new TestUi(), server);
    var options = WebOptions(11);
    options.WebExecutionMode = "compatible";
    var plan = await cli.BuildPlanAsync(options, carousel, dotnet, ct);
    runner.OnPublish = command => WritePublish(plan with
    {
        BuildId = PublishBuildId(command),
    });
    var run = cli.RunAsync(options, ct);
    if (await Task.WhenAny(server.Started.Task, run).WaitAsync(ct) == run) await run;
    await server.Started.Task.WaitAsync(ct);
    Require(!run.IsCompleted && !server.Isolated && !server.LaunchBrowser, "Server was detached or preview options changed.");
    Require(server.WebRoot == plan.WebRoot, "Build output was served instead of publish output.");
    server.Stopped.SetResult();
    await run.WaitAsync(ct);
});

foreach (var isolated in new[] { true, false })
{
    Test($"Real HTTP preview: isolation={isolated}, assets, missing files and shutdown", async () =>
    {
        var webRoot = Path.Combine(root, "http-" + isolated);
        Directory.CreateDirectory(webRoot);
        File.WriteAllText(Path.Combine(webRoot, "index.html"), "<html>Published preview</html>");
        File.WriteAllText(Path.Combine(webRoot, "module.mjs"), "export const ready = true;");
        File.WriteAllBytes(Path.Combine(webRoot, "app.wasm"), [0, 97, 115, 109, 1, 0, 0, 0]);
        File.WriteAllText(Path.Combine(webRoot, "doroti.runtime-profile.json"), "{}");
        var framework = Path.Combine(webRoot, "runtimes", "threaded", "_framework");
        Directory.CreateDirectory(framework);
        File.WriteAllBytes(Path.Combine(framework, "dotnet.native.0g3s39b0y2.wasm"), [0, 97, 115, 109, 1, 0, 0, 0]);
        File.WriteAllBytes(Path.Combine(framework, "dotnet.native.0g3s39b0y2.wasm.br"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(framework, "dotnet.native.0g3s39b0y2.wasm.gz"), [4, 5, 6, 7]);
        File.WriteAllText(Path.Combine(framework, "dotnet.js"), "export {};");
        File.WriteAllText(Path.Combine(root, "outside.txt"), "outside-publish-root");
        var ui = new TestUi();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var serving = new WebPreviewServer(ui).RunAsync(webRoot, 0, isolated, false, stop.Token);
        try
        {
            if (await Task.WhenAny(ui.Address.Task, serving) == serving) await serving;
            var address = await ui.Address.Task.WaitAsync(ct);
            using var client = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromMinutes(20) };
            using var page = await client.GetAsync("/", ct);
            Require(page.IsSuccessStatusCode && (await page.Content.ReadAsStringAsync(ct)).Contains("Published preview", StringComparison.Ordinal), "Published index was not served.");
            Require(page.Headers.CacheControl?.NoCache == true && page.Headers.CacheControl.NoStore == false, "Application HTML must be revalidated, not cached as fresh.");
            using (var profile = await client.GetAsync("/doroti.runtime-profile.json", ct))
                Require(profile.Headers.CacheControl?.NoStore == true, "Runtime profile can be reused from cache.");
            const string nativeWasm = "/runtimes/threaded/_framework/dotnet.native.0g3s39b0y2.wasm";
            foreach (var (accept, encoding, length) in new[] { ("br, gzip", "br", 3), ("gzip", "gzip", 4), ("br;q=0, gzip", "gzip", 4), ("identity", (string?)null, 8) })
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, nativeWasm);
                request.Headers.TryAddWithoutValidation("Accept-Encoding", accept);
                using var asset = await client.SendAsync(request, ct);
                Require(asset.IsSuccessStatusCode && asset.Content.Headers.ContentType?.MediaType == "application/wasm" &&
                    asset.Content.Headers.ContentEncoding.SingleOrDefault() == encoding &&
                    (await asset.Content.ReadAsByteArrayAsync(ct)).Length == length, $"Precompressed selection failed for '{accept}'.");
                Require(asset.Headers.CacheControl is { Public: true, NoCache: false } cacheControl && cacheControl.MaxAge == TimeSpan.FromDays(365) &&
                    cacheControl.Extensions.Any(value => value.Name == "immutable") && asset.Headers.Vary.Contains("Accept-Encoding"),
                    "Fingerprinted runtime asset is not immutable per encoding.");
                if (isolated) Require(asset.Headers.GetValues("Cross-Origin-Resource-Policy").Single() == "same-origin", "Immutable asset lost isolation headers.");
                using var revalidate = new HttpRequestMessage(HttpMethod.Get, nativeWasm);
                revalidate.Headers.TryAddWithoutValidation("Accept-Encoding", accept);
                revalidate.Headers.IfNoneMatch.Add(asset.Headers.ETag!);
                using var notModified = await client.SendAsync(revalidate, ct);
                Require(notModified.StatusCode == HttpStatusCode.NotModified, "ETag revalidation did not return 304.");
            }
            using (var stable = await client.GetAsync("/runtimes/threaded/_framework/dotnet.js", ct))
                Require(stable.IsSuccessStatusCode && stable.Headers.CacheControl?.NoCache == true, "Unfingerprinted framework file must be revalidated.");
            Require(page.Headers.TryGetValues("Cross-Origin-Opener-Policy", out var coop) == isolated, "COOP isolation mode mismatch.");
            if (isolated) Require(coop!.Single() == "same-origin" && page.Headers.GetValues("Cross-Origin-Embedder-Policy").Single() == "require-corp", "Threaded isolation headers are incomplete.");
            using var wasm = await client.GetAsync("/app.wasm", ct);
            Require(wasm.Content.Headers.ContentType?.MediaType == "application/wasm" && (await wasm.Content.ReadAsByteArrayAsync(ct)).Length == 8, "WASM MIME/content changed.");
            using var module = await client.GetAsync("/module.mjs", ct);
            Require(module.Content.Headers.ContentType?.MediaType == "text/javascript", "Module MIME is wrong.");
            using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/app.wasm"), ct);
            Require(head.Content.Headers.ContentLength == 8 && (await head.Content.ReadAsByteArrayAsync(ct)).Length == 0, "HEAD response returned a body or lost its length.");
            foreach (var path in new[] { "/_framework/missing", "/runtimes/missing/file.wasm", "/missing.js", "/%2e%2e/outside.txt" })
            {
                using var missing = await client.GetAsync(path, ct);
                Require(missing.StatusCode == HttpStatusCode.NotFound, "A missing/outside asset was served: " + path);
            }
            using var route = await client.GetAsync("/gallery/components", ct);
            Require(route.IsSuccessStatusCode && (await route.Content.ReadAsStringAsync(ct)).Contains("Published preview", StringComparison.Ordinal), "Client route fallback failed.");
            try
            {
                await new WebPreviewServer(new TestUi()).RunAsync(webRoot, address.Port, isolated, false, ct);
                throw new Exception("Occupied port was silently replaced.");
            }
            catch (IOException) { }
        }
        finally
        {
            stop.Cancel();
            await serving.WaitAsync(ct);
        }
        var released = await ui.Address.Task;
        using var listener = new TcpListener(IPAddress.Loopback, released.Port);
        listener.Start();
        Require(ui.Lines.Any(line => line.Contains("Preview server stopped.", StringComparison.Ordinal)), "Server shutdown did not complete.");
    });
}

var failures = 0;
foreach (var (name, run) in checks)
{
    try { await run().WaitAsync(ct); Console.WriteLine("PASS " + name); }
    catch (Exception error) { failures++; Console.Error.WriteLine($"FAIL {name}\n{error}"); }
}
Console.WriteLine($"{checks.Count - failures}/{checks.Count} deploy-helper checks passed. Fixtures: {root}");
return failures == 0 ? 0 : 1;

static string PublishBuildId(Command command)
{
    const string prefix = "-p:DorotiWebBuildId=";
    return command.Arguments.Single(argument => argument.StartsWith(prefix, StringComparison.Ordinal))[prefix.Length..];
}

void WritePublish(WebPublishPlan plan)
{
    Directory.CreateDirectory(plan.WebRoot);
    File.WriteAllText(Path.Combine(plan.WebRoot, "index.html"), "<html>Published fixture</html>");
    File.WriteAllText(Path.Combine(plan.WebRoot, "doroti.runtime-profile.json"), JsonSerializer.Serialize(new
    {
        schemaVersion = 1, buildId = plan.BuildId, threads = plan.ExecutionMode == "threaded", runtimeContract = $"mono-{plan.DotnetVersion}",
        provenance = new { sdk = plan.Sdk, targetFramework = $"net{plan.DotnetVersion}.0", configuration = plan.Configuration,
            aot = plan.Mode == "MonoAot" ? "true" : "false", interpretWidgetTree = plan.InterpretWidgetTree ? "true" : "false" },
    }));
}

sealed class FakeRunner(string sdks) : ICommandRunner
{
    public int Publishes { get; private set; }
    public Action<Command>? OnPublish { get; set; }
    public Func<Command, CancellationToken, Task<string>>? OnTunnel { get; set; }
    public Task<string> RunAsync(Command command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (command.Arguments.Contains("--list-sdks")) return Task.FromResult(sdks);
        if (command.FileName == "pwsh" && OnTunnel is { } tunnel)
            return tunnel(command, cancellationToken);
        if (!command.Arguments.Contains("publish")) throw new Exception("Unexpected command: " + command.Display);
        Publishes++;
        OnPublish?.Invoke(command);
        return Task.FromResult("");
    }
}

sealed class MobileBuildRunner(string repository, string repositorySdk = "10.0.403") : ICommandRunner
{
    public Task<string> RunAsync(Command command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (command.FileName == "sysctl") return Task.FromResult("1");
        if (command.Arguments.SequenceEqual(["--version"]))
            return Task.FromResult(command.WorkingDirectory == Path.Combine(repository, "Doroti") ? repositorySdk : "11.0.100");
        throw new Exception("Unexpected mobile build command: " + command.Display);
    }
}

sealed class FakeServer : IWebPreviewServer
{
    public int Calls { get; private set; }
    public string? WebRoot { get; private set; }
    public bool Isolated { get; private set; }
    public bool LaunchBrowser { get; private set; }
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task RunAsync(string webRoot, int port, bool isolated, bool launchBrowser, CancellationToken ct)
    {
        Calls++;
        WebRoot = webRoot;
        Isolated = isolated;
        LaunchBrowser = launchBrowser;
        Started.SetResult();
        await Stopped.Task.WaitAsync(ct);
    }
}

sealed class TestUi : IUserInterface
{
    public bool IsInteractive => false;
    public List<string> Lines { get; } = [];
    public TaskCompletionSource<Uri> Address { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void WriteLine(string message)
    {
        Lines.Add(message);
        const string prefix = "Preview URL: ";
        var index = message.IndexOf(prefix, StringComparison.Ordinal);
        if (index >= 0) Address.TrySetResult(new Uri(message[(index + prefix.Length)..].Split('\n')[0]));
    }
    public Task<string?> ReadLineAsync(CancellationToken cancellationToken) => throw new Exception("Unexpected interactive prompt.");
}

sealed class ScriptedUi(params string?[] inputs) : IUserInterface
{
    private readonly Queue<string?> answers = new(inputs);
    public bool IsInteractive => true;
    public int ReadCount { get; private set; }
    public List<string> Lines { get; } = [];
    public void WriteLine(string message) => Lines.Add(message);
    public Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReadCount++;
        if (answers.Count == 0) throw new Exception("Unexpected additional menu prompt.");
        return Task.FromResult<string?>(answers.Dequeue());
    }
}
