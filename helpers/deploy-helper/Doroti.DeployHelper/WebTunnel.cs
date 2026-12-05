using System.Globalization;

namespace Doroti.DeployHelper;

internal sealed class WebTunnel(string repositoryRoot, ICommandRunner runner, IUserInterface ui)
{
    public async Task PublishAndStartAsync(WebPublishPlan plan, int? port, bool launchBrowser, CancellationToken ct)
    {
        var helper = Path.Combine(repositoryRoot, "helpers", "deploy-helper");
        var script = Path.Combine(helper, "deploy-tunnel.ps1");
        if (!File.Exists(script)) throw new DeployException($"Quick Tunnel script not found: {script}");

        // Keep the previously served files off the network while publishing into the same directory.
        using var operation = AcquireLock(Path.Combine(helper, "cloudflared", "operation.lock"));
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
        try
        {
            // The script bounds startup, then owns the preview until Ctrl+C or a container exit.
            await runner.RunAsync(TunnelCommand("start", startArguments, null), ct);
        }
        catch (Exception error) when (error is OperationCanceledException or DeployException)
        {
            // The process runner may terminate PowerShell before it can clean up its containers.
            try { await runner.RunAsync(stop, CancellationToken.None); }
            catch (DeployException cleanupError) { ui.WriteLine($"Could not stop the Quick Tunnel: {cleanupError.Message}"); }
            throw;
        }
    }

    private static FileStream AcquireLock(string path)
    {
        try { return File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) { throw new DeployException($"Cannot acquire the Quick Tunnel lock at {path}: {error.Message}"); }
    }
}
