using System.Globalization;
using System.Text.RegularExpressions;

namespace Doroti.DeployHelper;

internal sealed partial class WebTunnel(string repositoryRoot, ICommandRunner runner, IUserInterface ui)
{
    public async Task PublishAndStartAsync(WebPublishPlan plan, int? port, bool launchBrowser, CancellationToken ct,
        string provider = "cloudflared")
    {
        var helper = Path.Combine(repositoryRoot, "helpers", "deploy-helper");
        // The script checks this too, but only after the publish that the helper runs first.
        if (provider == "ngrok" && !HasNgrokToken(Path.Combine(helper, "tunnel", ".env")))
            throw new DeployException($"The ngrok tunnel needs NGROK_AUTHTOKEN. Copy {Path.Combine(helper, "tunnel", ".env.example")} " +
                "to .env beside it and put the authtoken from https://dashboard.ngrok.com/get-started/your-authtoken there.");
        var script = Path.Combine(helper, "deploy-tunnel.ps1");
        if (!File.Exists(script)) throw new DeployException($"Tunnel script not found: {script}");

        // Keep the previously served files off the network while publishing into the same directory.
        using var operation = AcquireLock(Path.Combine(helper, "tunnel", "operation.lock"));
        Command TunnelCommand(string action, IReadOnlyList<string> arguments, int? timeout) => new("pwsh",
            ["-NoProfile", "-File", script, action, "-CallerOwnsLock", .. arguments], repositoryRoot,
            Capture: false, TimeoutSeconds: timeout, CaptureFailureOutput: true);

        var stop = TunnelCommand("stop", [], 60);
        await runner.RunAsync(stop, ct);
        await runner.RunAsync(plan.Command, ct);
        WebDeploymentCli.ValidatePublish(plan);

        var startArguments = new List<string> { "-SkipPublish", "-PublishRoot", plan.WebRoot };
        if (port is { } previewPort) startArguments.AddRange(["-Port", previewPort.ToString(CultureInfo.InvariantCulture)]);
        if (launchBrowser) startArguments.Add("-OpenBrowser");
        if (provider != "cloudflared") startArguments.AddRange(["-Provider", provider]);
        try
        {
            // The script bounds startup, then owns the preview until Ctrl+C or a container exit.
            await runner.RunAsync(TunnelCommand("start", startArguments, null), ct);
        }
        catch (Exception error) when (error is OperationCanceledException or DeployException)
        {
            // The process runner may terminate PowerShell before it can clean up its containers.
            try { await runner.RunAsync(stop, CancellationToken.None); }
            catch (DeployException cleanupError) { ui.WriteLine($"Could not stop the tunnel: {cleanupError.Message}"); }
            throw;
        }
    }

    // Compose gives the ngrok container the token of the environment or, failing that, of the settings file.
    private static bool HasNgrokToken(string settings) =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NGROK_AUTHTOKEN")) ||
        File.Exists(settings) && File.ReadLines(settings).Any(line => NgrokTokenLine().IsMatch(line));

    [GeneratedRegex("""^\s*NGROK_AUTHTOKEN\s*=\s*["']?[^\s"'#]""")]
    private static partial Regex NgrokTokenLine();

    private static FileStream AcquireLock(string path)
    {
        try { return File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) { throw new DeployException($"Cannot acquire the tunnel lock at {path}: {error.Message}"); }
    }
}
