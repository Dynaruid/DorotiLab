using System.ComponentModel;
using System.Text.Json;
using System.Xml;

namespace Doroti.DeployHelper;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        try
        {
            var options = Options.Parse(args);
            if (options.Help)
            {
                Console.WriteLine(Options.HelpText);
                return 0;
            }
            var ui = new ConsoleUi();
            var platform = await new Selector(ui).SelectAsync("Platform", Options.Platforms,
                item => item switch
                {
                    "windows" => "Windows App SDK",
                    "windows-maui" => "Windows MAUI",
                    _ => item,
                }, "--platform / -Platform", cancellation.Token, options.Platform, (item, value) => item == value);
            options.Platform = platform;
            options.ValidateForPlatform(platform);
            var runner = new ProcessRunner(ui);
            var repository = FindRepository();
            if (platform == "ios")
            {
                if (!OperatingSystem.IsMacOS()) throw new DeployException("iOS deployment requires macOS and Xcode.");
                foreach (var tool in new[] { "xcrun", "security", "plutil" }) _ = Executables.Resolve(tool);
                await new IosDeploymentCli(repository, runner, ui).RunAsync(options, cancellation.Token);
            }
            else if (platform == "android")
                await new AndroidDeploymentCli(repository, runner, ui).RunAsync(options, cancellation.Token);
            else if (platform is "windows" or "windows-maui")
                await new WindowsDeploymentCli(repository, runner, ui).RunAsync(options, cancellation.Token);
            else
                await new WebDeploymentCli(repository, runner, ui, new WebPreviewServer(ui)).RunAsync(options, cancellation.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("\nCancelled.");
            return 130;
        }
        catch (Exception error) when (error is DeployException or IOException or Win32Exception
                                      or JsonException or XmlException or FormatException)
        {
            Console.Error.WriteLine($"Error: {error.Message}");
            return 1;
        }
    }

    private static string FindRepository()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "global.json")) &&
                    File.Exists(Path.Combine(directory.FullName, "samples/DorotiCupertinoApp2/ios/DorotiCupertinoApp2.iOS.csproj")))
                    return CanonicalCase(directory);
        throw new DeployException("Cannot locate the DorotiLab repository from the CLI location or current directory.");
    }

    // VS Code terminals start in "c:\..." while other shells use "C:\...". MSBuild
    // writes the project path into each project's generated editorconfig, so a
    // case change alone recompiles every library and reruns the whole Web AOT.
    // Use the casing stored on disk for every segment, and an upper-case drive.
    private static string CanonicalCase(DirectoryInfo directory)
    {
        if (!OperatingSystem.IsWindows()) return directory.FullName;
        var names = new Stack<string>();
        for (; directory.Parent is { } parent; directory = parent)
            names.Push(parent.EnumerateDirectories(directory.Name).FirstOrDefault()?.Name ?? directory.Name);
        var root = directory.FullName;
        if (root.Length >= 2 && root[1] == ':') root = char.ToUpperInvariant(root[0]) + root[1..];
        return Path.Combine([root, .. names]);
    }
}
