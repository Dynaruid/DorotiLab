using System.Text.Json;
using System.Text.RegularExpressions;

namespace Doroti.DeployHelper;

public sealed record WebSdk(string Version, string Directory, int Major)
{
    public string VersionDirectory => Path.Combine(Directory, Version);
    public string EntryPoint => Path.Combine(VersionDirectory, "dotnet.dll");
}

public sealed record WebPublishPlan(Command Command, string WebRoot, string Sdk, int DotnetVersion,
    string Mode, string Configuration, string ExecutionMode, string BuildId, bool InterpretWidgetTree);

public sealed class WebDeploymentCli(string repositoryRoot, ICommandRunner runner, IUserInterface ui, IWebPreviewServer server)
{
    public string RepositoryRoot { get; } = Path.GetFullPath(repositoryRoot);

    public static IReadOnlyList<WebSdk> ParseSdks(string output) => output.Split('\n')
        .Select(line => Regex.Match(line.Trim(), @"^(\d+\.\d+\.\d+)\s+\[(.+)\]$"))
        .Where(match => match.Success)
        .Select(match => new WebSdk(match.Groups[1].Value, match.Groups[2].Value, Version.Parse(match.Groups[1].Value).Major))
        .Where(sdk => sdk.Major is 10 or 11)
        .OrderByDescending(sdk => Version.Parse(sdk.Version)).ToArray();

    public async Task<WebPublishPlan> BuildPlanAsync(Options options, SampleApp app, string dotnet, CancellationToken ct)
    {
        options.ValidateForPlatform("web");
        var sdks = ParseSdks(await runner.RunAsync(new(dotnet, ["--list-sdks"], RepositoryRoot), ct));
        var sdkForNet11 = sdks.FirstOrDefault(sdk => sdk.Major == 11);
        var sdkForNet10 = sdks.FirstOrDefault(sdk => sdk.Major == 10) ?? sdkForNet11;
        var available = new List<(int FrameworkVersion, WebSdk Sdk)>();
        if (sdkForNet10 is not null) available.Add((10, sdkForNet10));
        if (sdkForNet11 is not null) available.Add((11, sdkForNet11));
        if (ui.IsInteractive && !options.DotnetVersionSpecified)
        {
            var selected = await new Selector(ui).SelectAsync("Web .NET target framework", available,
                choice => $".NET {choice.FrameworkVersion} / SDK {choice.Sdk.Version}" + (choice.FrameworkVersion == 11 ? " (qualification preview)" : ""),
                "--dotnet-version / -DotnetVersion", ct, defaultIndex: available.Count == 0 ? null : 0);
            options.DotnetVersion = selected.FrameworkVersion;
        }
        var sdk = available.SingleOrDefault(choice => choice.FrameworkVersion == options.DotnetVersion).Sdk
                  ?? throw new DeployException($"No compatible stable SDK is installed for net{options.DotnetVersion}.0 Web builds.");
        if (!File.Exists(sdk.EntryPoint)) throw new DeployException($"SDK entry point not found: {sdk.EntryPoint}");
        await SelectBuildOptionsAsync(options, ct);
        options.ValidateForPlatform("web");
        var configuration = options.Configuration ?? "Release";
        var mode = options.Mode ?? (configuration == "Release" ? "MonoAot" : "Mono");
        var execution = options.WebExecutionMode ?? "threaded";
        // A shared tunnel can be opened on Safari, whose worker stack is too
        // small for the recursive AOT widget mount. Local AOT comparisons
        // still include the widget assemblies.
        var interpretWidgetTree = SharesOverTunnel(options) && mode == "MonoAot";
        var buildId = Guid.NewGuid().ToString("N");
        var artifacts = Path.Combine(RepositoryRoot, "Doroti", "artifacts",
            $"{app.ArtifactSlug}-web-{(mode == "MonoAot" ? "aot" : "mono")}-net{options.DotnetVersion}-{configuration.ToLowerInvariant()}-{execution}" +
            (SharesOverTunnel(options) ? "-tunnel" : ""));
        var publish = Path.Combine(artifacts, "publish");
        var arguments = new List<string>
        {
            // Invoke the selected SDK directly; neither repository global.json is changed.
            sdk.EntryPoint, "publish", app.WebProject(RepositoryRoot), "--disable-build-servers", "-nr:false",
            "-c", configuration, "--artifacts-path", Path.Combine(artifacts, "build"), "-o", publish,
            $"-p:DorotiWebTargetFramework=net{options.DotnetVersion}.0", $"-p:DorotiWebExecutionMode={execution}",
            // Publish reevaluates static web assets in inner builds. A global ID
            // keeps their runtime profiles and the final validator in one generation.
            $"-p:DorotiWebBuildId={buildId}",
            $"-p:RunAOTCompilation={(mode == "MonoAot" ? "true" : "false")}",
            $"-p:DorotiWebInterpretWidgetTree={(interpretWidgetTree ? "true" : "false")}",
        };
        if (options.DotnetVersion == 11) arguments.Add("-p:DorotiWebQualificationProbe=true");
        ui.WriteLine($"\nSDK {sdk.Version} / net{options.DotnetVersion}.0 / {mode} / {configuration} / {execution}\nPublished files: {publish}");
        if (options.DotnetVersion == 11) ui.WriteLine(".NET 11 Web is a local qualification preview; product support remains gated.");
        return new(Command.DotnetBuild(dotnet, arguments, RepositoryRoot, sdk.VersionDirectory),
            Path.Combine(publish, "wwwroot"), sdk.Version, options.DotnetVersion, mode, configuration, execution, buildId, interpretWidgetTree);
    }

    private async Task SelectBuildOptionsAsync(Options options, CancellationToken ct)
    {
        if (!ui.IsInteractive) return;
        var select = new Selector(ui);
        if (options.Configuration is null)
        {
            string[] configurations = options.Mode == "MonoAot" ? ["Release"] : ["Release", "Debug"];
            options.Configuration = await select.SelectAsync("Web publish configuration", configurations,
                value => value == "Release" ? "Release (optimized publish)" : "Debug (non-AOT publish)",
                "--configuration / -Configuration", ct, defaultIndex: 0);
        }
        if (options.Mode is null)
        {
            string[] modes = options.Configuration == "Debug" ? ["Mono"] : ["MonoAot", "Mono"];
            options.Mode = await select.SelectAsync("Web compilation", modes,
                value => value == "MonoAot" ? "AOT (Mono WASM AOT; longer publish)" : "Non-AOT (Mono)",
                "--mode / -Mode", ct, defaultIndex: 0);
        }
        if (options.WebExecutionMode is null)
            options.WebExecutionMode = await select.SelectAsync("Web execution mode", new[] { "threaded", "compatible", "auto" },
                value => value switch
                {
                    "threaded" => "threaded (threads, isolation headers)",
                    "compatible" => "compatible (no threads)",
                    _ => "auto (publish both variants)",
                }, "--web-execution-mode / -WebExecutionMode", ct, defaultIndex: 0);
    }

    // Both tunnels serve the same publish from the same folder; only the container that carries it differs.
    private static bool SharesOverTunnel(Options options) => options.WebAction is "tunnel" or "ngrok";

    public static void ValidatePublish(WebPublishPlan plan)
    {
        if (!File.Exists(Path.Combine(plan.WebRoot, "index.html")))
            throw new DeployException($"Publish did not produce index.html in {plan.WebRoot}; preview was not started.");
        var profilePath = Path.Combine(plan.WebRoot, "doroti.runtime-profile.json");
        if (!File.Exists(profilePath)) throw new DeployException("Published runtime profile is missing; preview was not started.");
        using var document = JsonDocument.Parse(File.ReadAllText(profilePath));
        var profile = document.RootElement;
        static string? Text(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var valid = Text(profile, "buildId") == plan.BuildId && Text(profile, "runtimeContract") == $"mono-{plan.DotnetVersion}" &&
            profile.TryGetProperty("provenance", out var provenance) &&
            Text(provenance, "sdk") == plan.Sdk && Text(provenance, "targetFramework") == $"net{plan.DotnetVersion}.0" &&
            Text(provenance, "configuration") == plan.Configuration && Text(provenance, "aot") == (plan.Mode == "MonoAot" ? "true" : "false") &&
            Text(provenance, "interpretWidgetTree") == (plan.InterpretWidgetTree ? "true" : "false");
        if (plan.ExecutionMode == "auto")
            valid = valid && profile.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Object &&
                variants.TryGetProperty("threaded", out _) && variants.TryGetProperty("compatible", out _);
        else
            valid = valid && profile.TryGetProperty("threads", out var threads) &&
                threads.ValueKind == (plan.ExecutionMode == "threaded" ? JsonValueKind.True : JsonValueKind.False);
        if (!valid) throw new DeployException("Published runtime profile does not match the requested generation, SDK, runtime, AOT or execution mode; preview was not started.");
    }

    public async Task RunAsync(Options options, CancellationToken ct)
    {
        options.ValidateForPlatform("web");
        var dotnet = Executables.Resolve(options.DotnetPath);
        if (options.List)
        {
            ui.WriteLine("\nWeb samples");
            foreach (var item in SampleApp.For("web", "Web")) ui.WriteLine($"  {item.Key}: {item.WebProject(RepositoryRoot)}");
            ui.WriteLine("\nInstalled stable Web SDKs");
            foreach (var sdk in ParseSdks(await runner.RunAsync(new(dotnet, ["--list-sdks"], RepositoryRoot), ct)))
                ui.WriteLine($"  {sdk.Version}: {sdk.EntryPoint}");
            return;
        }
        var app = await new Selector(ui).SelectAsync("Sample app", SampleApp.For("web", "Web", options.App), item => item.Folder, "--app / -App", ct,
            options.App, (item, value) => item.Key.Equals(value, StringComparison.OrdinalIgnoreCase));
        options.WebAction ??= ui.IsInteractive
            ? await new Selector(ui).SelectAsync("Web deployment", new[] { "localhost", "tunnel", "ngrok", "build" },
                value => value switch
                {
                    "localhost" => "Localhost preview",
                    "tunnel" => "Cloudflare Quick Tunnel (public HTTPS)",
                    "ngrok" => "ngrok tunnel (public HTTPS, needs NGROK_AUTHTOKEN in tunnel/.env)",
                    _ => "Build only (publish files)",
                }, "--web-action / -WebAction", ct, defaultIndex: 0)
            : "localhost";
        var plan = await BuildPlanAsync(options, app, dotnet, ct);
        if (options.DryRun)
        {
            ui.WriteLine("\nDry run: " + plan.Command.Display);
            ui.WriteLine(options.WebAction switch
            {
                "tunnel" or "ngrok" => $"After a successful publish: share {plan.WebRoot} over " +
                    (options.WebAction == "ngrok" ? "an ngrok tunnel." : "a Cloudflare Quick Tunnel.") +
                    (options.NoLaunch ? "" : " Open the HTTPS URL in the default browser.") +
                    " Press Ctrl+C to stop the tunnel and web server.",
                "build" => $"Build only: publish to {plan.WebRoot} and exit.",
                _ => $"After a successful publish: serve {plan.WebRoot} on 127.0.0.1:{(options.Port is null or 0 ? "<automatic>" : options.Port.Value.ToString())}" +
                    (options.NoLaunch ? "." : "; open the default browser.") + " Stop the server with Ctrl+C to exit deploy-helper.",
            });
            return;
        }
        if (SharesOverTunnel(options))
        {
            await new WebTunnel(RepositoryRoot, runner, ui).PublishAndStartAsync(plan, options.Port, !options.NoLaunch, ct,
                options.WebAction == "ngrok" ? "ngrok" : "cloudflared");
            return;
        }
        await runner.RunAsync(plan.Command, ct);
        ValidatePublish(plan);
        if (options.WebAction == "build") ui.WriteLine($"Web publish complete: {plan.WebRoot}");
        else await server.RunAsync(plan.WebRoot, options.Port ?? 0, plan.ExecutionMode != "compatible", !options.NoLaunch, ct);
    }
}
