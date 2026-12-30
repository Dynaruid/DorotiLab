using System.Text.RegularExpressions;

namespace Doroti.DeployHelper;

public sealed class Options
{
    internal static readonly string[] Platforms = ["ios", "android", "web", "windows", "windows-maui"];

    public string? Platform { get; set; }
    public string? App { get; set; }
    public string Target { get; set; } = "auto";
    public string? Device { get; set; }
    private int? dotnetVersion;
    public int DotnetVersion
    {
        get => GetDotnetVersion(Platform);
        set => dotnetVersion = value;
    }
    public bool DotnetVersionSpecified => dotnetVersion.HasValue;
    internal int GetDotnetVersion(string? platform) => dotnetVersion ?? (platform == "ios" ? 11 : 10);
    public string? Mode { get; set; }
    public string? Configuration { get; set; }
    public string? CodesignKey { get; set; }
    public string? CodesignProvision { get; set; }
    public string DotnetPath { get; set; } = "dotnet";
    public string AdbPath { get; set; } = "adb";
    public string? WebAction { get; set; }
    public string? WebExecutionMode { get; set; }
    public int? Port { get; set; }
    public Dictionary<string, string> Extras { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Environment { get; } = new(StringComparer.Ordinal);
    public bool SkipXcodeValidation { get; set; }
    public bool NoLaunch { get; set; }
    public bool List { get; set; }
    public bool DryRun { get; set; }
    public bool Help { get; set; }

    public static Options Parse(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var option = args[i];
            string Value()
            {
                if (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
                    throw new DeployException($"Missing value for {option}.");
                return args[i];
            }
            string Choice(params string[] choices)
            {
                var value = Value();
                return choices.FirstOrDefault(choice => choice.Equals(value, StringComparison.OrdinalIgnoreCase))
                       ?? throw new DeployException($"{option} must be one of: {string.Join(", ", choices)}.");
            }
            switch (option)
            {
                case "--platform": options.Platform = Choice(Platforms); break;
                case "--app": options.App = Choice(SampleApp.All.Select(app => app.Key).ToArray()); break;
                case "--target": options.Target = Choice("auto", "device", "simulator", "emulator"); break;
                case "--device": case "--serial": options.Device = Value(); break;
                case "--dotnet-version": options.DotnetVersion = int.Parse(Choice("10", "11")); break;
                case "--mode": options.Mode = Choice("Mono", "NativeAot", "CoreClr", "MonoAot", "CoreClrJit", "CoreClrR2R"); break;
                case "--configuration": options.Configuration = Choice("Debug", "Release"); break;
                case "--codesign-key": options.CodesignKey = Value(); break;
                case "--codesign-provision": options.CodesignProvision = Value(); break;
                case "--dotnet-path": options.DotnetPath = Value(); break;
                case "--adb-path": options.AdbPath = Value(); break;
                case "--web-action": options.WebAction = Choice("localhost", "tunnel", "ngrok", "build"); break;
                case "--web-execution-mode": options.WebExecutionMode = Choice("threaded", "compatible", "auto"); break;
                case "--port":
                    if (!int.TryParse(Value(), out var port) || port is < 0 or > 65535)
                        throw new DeployException("--port must be 0 (automatic) or a port from 1 to 65535.");
                    options.Port = port;
                    break;
                case "--extra":
                    var extra = Value();
                    var extraSeparator = extra.IndexOf('=');
                    if (extraSeparator <= 0 || !Regex.IsMatch(extra[..extraSeparator], "^[A-Za-z_][A-Za-z0-9_]*$") || extra.Contains('\0'))
                        throw new DeployException("Use KEY=VALUE for an Android string Intent extra.");
                    options.Extras[extra[..extraSeparator]] = extra[(extraSeparator + 1)..];
                    break;
                case "--env":
                    var entry = Value();
                    var separator = entry.IndexOf('=');
                    if (separator <= 0 || !Regex.IsMatch(entry[..separator], "^[A-Za-z_][A-Za-z0-9_]*$"))
                        throw new DeployException("Use NAME=VALUE, for example --env DOROTI_IOS_GRAPHITE=1.");
                    options.Environment[entry[..separator]] = entry[(separator + 1)..];
                    break;
                case "--skip-xcode-validation": options.SkipXcodeValidation = true; break;
                case "--no-launch": options.NoLaunch = true; break;
                case "--list": options.List = true; break;
                case "--dry-run": options.DryRun = true; break;
                case "--help": case "-h": options.Help = true; break;
                default: throw new DeployException($"Unknown option: {option}. Use --help.");
            }
        }
        return options;
    }

    public void ValidateForPlatform(string platform)
    {
        if (platform != "web" && (WebAction is not null || WebExecutionMode is not null || Port is not null))
            throw new DeployException("--web-action, --web-execution-mode and --port are only available for Web.");
        if (platform == "ios")
        {
            if (Target == "emulator" || Mode is not (null or "Mono" or "NativeAot" or "CoreClr") || Extras.Count > 0 || AdbPath != "adb")
                throw new DeployException("iOS uses --target auto|device|simulator and --mode CoreClr|NativeAot|Mono. Android extras/adb options are unavailable.");
            if (GetDotnetVersion(platform) == 11 && Mode == "Mono")
                throw new DeployException("iOS Mono requires .NET 10. Use --dotnet-version 10 or --mode CoreClr.");
            if (GetDotnetVersion(platform) == 10 && Mode == "CoreClr")
                throw new DeployException("iOS CoreClr requires .NET 11. Use --dotnet-version 11 or --mode Mono.");
        }
        else if (platform == "android")
        {
            if (Target == "simulator" || Mode is not (null or "Mono" or "MonoAot" or "CoreClrJit" or "CoreClrR2R"))
                throw new DeployException("Android uses --target auto|device|emulator and --mode Mono|MonoAot|CoreClrJit|CoreClrR2R.");
            if (CodesignKey is not null || CodesignProvision is not null || SkipXcodeValidation)
                throw new DeployException("Codesign and Xcode options are only available for iOS.");
            if (Environment.Count > 0)
                throw new DeployException("Android launches accept --extra KEY=VALUE Intent extras, not --env. The app must handle the requested extra.");
            if (GetDotnetVersion(platform) == 11 && Mode is "Mono" or "MonoAot")
                throw new DeployException("This .NET 11 Android profile supports CoreClrJit or CoreClrR2R; use .NET 10 for Mono/MonoAot.");
            if (Configuration == "Debug" && Mode == "MonoAot")
                throw new DeployException("MonoAot requires Release. Use --mode Mono for an Android Debug build.");
        }
        else if (platform == "web")
        {
            if (Target != "auto" || Device is not null || Extras.Count > 0 || Environment.Count > 0 ||
                AdbPath != "adb" || CodesignKey is not null || CodesignProvision is not null || SkipXcodeValidation)
                throw new DeployException("Use device, signing, adb, extra and launch environment options with the platform they apply to.");
            if (Mode is not (null or "Mono" or "MonoAot"))
                throw new DeployException("Web uses --mode Mono (non-AOT) or MonoAot (Mono WASM AOT). CoreCLR/NativeAOT WASM are unavailable.");
            if (Configuration == "Debug" && Mode == "MonoAot")
                throw new DeployException("Web MonoAot requires Release. Use --mode Mono for a Debug publish.");
            if (WebAction is not (null or "localhost" or "tunnel" or "ngrok" or "build"))
                throw new DeployException("Web requires --web-action localhost|tunnel|ngrok|build.");
            if (WebExecutionMode is not (null or "threaded" or "compatible" or "auto") || Port is < 0 or > 65535)
                throw new DeployException("Web requires --web-execution-mode threaded|compatible|auto and --port 0..65535.");
        }
        else if (platform is "windows" or "windows-maui")
        {
            if (Target != "auto" || Device is not null || Extras.Count > 0 || AdbPath != "adb" ||
                CodesignKey is not null || CodesignProvision is not null || SkipXcodeValidation)
                throw new DeployException("Windows publishes and runs locally. Device, signing, adb and Android extras are unavailable.");
            var mode = platform == "windows-maui" ? "CoreClrJit" : "NativeAot";
            if (GetDotnetVersion(platform) != 10 || Configuration is not (null or "Release") || (Mode is not null && Mode != mode))
                throw new DeployException($"{platform} uses .NET 10, Release and {mode} (win-x64).");
        }
        else throw new DeployException($"Unknown platform: {platform}.");
    }

    public const string HelpText = """
        Select and deploy Doroti samples on iOS/Android, publish Web previews, or run Windows App SDK and Windows MAUI samples.

        From helpers/deploy-helper, run dotnet run --project Doroti.DeployHelper -- [options]

        Web: omitted options open selection menus in an interactive terminal.
        Press Enter for defaults: localhost / .NET 10 / Release / MonoAot / threaded. AOT takes longer to publish.
        Redirected input uses the defaults below; explicit options skip their menus.

          --platform ios|android|web|windows|windows-maui  Omit to select interactively.
                                          'windows' selects Windows App SDK. iOS requires macOS.
          --app Sample2|Testbed|Carousel|Gem  Omit to select the sample interactively.
                                          Gem has Android, Web and Windows App SDK runners only.
          --target auto|device|simulator|emulator  Default: combined targets; simulator is iOS, emulator is Android.
          --device ID, --serial ID          iOS UDID/CoreDevice ID or exact adb serial.
          --dotnet-version 10|11           App target framework. Default: 11 for iOS, 10 elsewhere.
                                          Web .NET 10 uses SDK 10 with wasm-tools or SDK 11 with wasm-tools-net10.
          --mode MODE                     iOS: CoreClr|NativeAot with .NET 11, Mono|NativeAot with .NET 10.
                                          iOS defaults: device Release NativeAot, other builds CoreClr (.NET 11) or Mono (.NET 10).
                                          Android: Mono|MonoAot|CoreClrJit|CoreClrR2R.
                                          Android defaults: .NET 10 Release MonoAot/Debug Mono, .NET 11 CoreClrR2R.
                                          Web: Mono|MonoAot; Release defaults to MonoAot, Debug to Mono. Publish only.
                                          Windows App SDK: .NET 10 / Release / NativeAot / win-x64.
                                          Windows MAUI: .NET 10 / Release / CoreClrJit / win-x64.
          --configuration Debug|Release    Default: iOS device/Android/Web Release; iOS simulator Debug.
          --web-action localhost|tunnel|ngrok|build  Web only; default: localhost. tunnel (Cloudflare Quick Tunnel) and ngrok
                                          require PowerShell 7 and Docker Compose; ngrok also NGROK_AUTHTOKEN in tunnel/.env.
          --web-execution-mode threaded|compatible|auto  Web only; default: threaded.
          --port 0..65535                  Web preview port (0: automatic). Localhost defaults to 0; tunnel defaults to 5089.
          --codesign-key NAME_OR_SHA1      Exact development identity; omit to select.
          --codesign-provision UUID_OR_NAME  Compatible development profile; omit to select.
          --dotnet-path PATH               dotnet executable for app builds.
          --adb-path PATH                  Android adb executable; SDK locations are also searched.
          --skip-xcode-validation          iOS only: ValidateXcodeVersion=false for this build.
          --env NAME=VALUE                 iOS/Windows launch environment; repeat as needed.
          --extra KEY=VALUE                Android string Intent extra; repeat as needed.
          --no-launch                      Mobile: install only. Web: serve only. Windows: publish only.
          --list                           Inventory only; do not build.
          --dry-run                        Select and inspect; do not build, publish, serve, boot, install or launch.
          --help, -h                       Show this help.
        """;
}
