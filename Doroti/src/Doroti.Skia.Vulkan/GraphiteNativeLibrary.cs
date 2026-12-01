using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using SkiaSharp;

namespace Doroti.Skia.Vulkan;

/// <summary>Location and package identity for a desktop Skia native asset.</summary>
public sealed record GraphiteNativeAsset(
    string NativePath,
    string PackageId,
    string Version,
    string Rid
);

/// <summary>Select one native asset for the process before creating any Skia object.</summary>
public static unsafe class GraphiteNativeLibrary
{
    private static readonly object Gate = new();
    private static nint _module;
    private static GraphiteNativeAsset? _selectedAsset;
    private static bool _androidAssetSelected;
    public static bool IsAssetSelected => _selectedAsset is not null || _androidAssetSelected;

    [StructLayout(LayoutKind.Sequential)]
    private struct DlInfo
    {
        public nint FileName,
            Base,
            Symbol,
            Address;
    }

    [DllImport("libdl.so", EntryPoint = "dladdr")]
    private static extern int DlAddress(nint address, out DlInfo info);

    [DllImport("libdl.so.2", EntryPoint = "dladdr")]
    private static extern int DlAddressLinux(nint address, out DlInfo info);

    /// <summary>Locate the native asset deployed beside the desktop application.</summary>
    public static GraphiteNativeAsset GetPackagedAsset()
    {
        var windows = OperatingSystem.IsWindows();
        if (!windows && !OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException();
        }

        return new(
            Path.Combine(
                AppContext.BaseDirectory,
                windows ? "libSkiaSharp.dll" : "libSkiaSharp.so"
            ),
            windows ? "SkiaSharp.NativeAssets.Win32" : "SkiaSharp.NativeAssets.Linux",
            GetManagedVersion(),
            windows ? "win-x64" : "linux-x64"
        );
    }

    private static string GetManagedVersion() =>
        typeof(SKGraphiteContext)
            .Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+', 2)[0];

    /// <summary>Verify a standalone APK's native entry before normal Android/AOT binding.</summary>
    public static void ConfigureAndroid(string apkPath, string nativeLibraryDirectory) =>
        ConfigureAndroid(apkPath, nativeLibraryDirectory, null);

    /// <summary>Verify the installed base and split APKs before normal Android/AOT binding.</summary>
    public static void ConfigureAndroid(
        string apkPath,
        string nativeLibraryDirectory,
        IEnumerable<string>? splitApkPaths
    )
    {
        if (!OperatingSystem.IsAndroid())
        {
            throw new PlatformNotSupportedException();
        }

        lock (Gate)
        {
            if (_module != 0)
            {
                if (!_androidAssetSelected)
                {
                    throw new InvalidOperationException("Another Skia asset was already selected.");
                }

                return;
            }
            var abi = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.Arm64 => "arm64-v8a",
                Architecture.X64 => "x86_64",
                _ => throw new PlatformNotSupportedException(
                    "Official Graphite supports Android arm64/x64."
                ),
            };
            var version = GetManagedVersion();
            var containingApk = AndroidGraphiteApkAsset.FindContainingApk(apkPath, splitApkPaths, abi);
            var extracted = Path.Combine(nativeLibraryDirectory, "libSkiaSharp.so");
            var module = NativeLibrary.Load(
                "libSkiaSharp.so",
                typeof(GraphiteNativeLibrary).Assembly,
                null
            );
            string loadedPath;
            try
            {
                var backendExport = RequireVulkanBackend(module);
                if (DlAddress(backendExport, out var location) == 0)
                {
                    throw new InvalidDataException("Cannot identify the loaded Android Skia module.");
                }

                loadedPath = Marshal.PtrToStringUTF8(location.FileName)!;
                if (!AndroidGraphiteApkAsset.MatchesLoadPath(loadedPath, containingApk, abi, extracted))
                {
                    throw new InvalidDataException(
                        "Android loaded Skia outside the APK or app native directory: " + loadedPath
                    );
                }

                NativeLibrary.SetDllImportResolver(
                    typeof(SKGraphiteContext).Assembly,
                    (library, _, _) => library is "libSkiaSharp" or "libSkiaSharp.so" ? module : 0
                );
            }
            catch
            {
                NativeLibrary.Free(module);
                throw;
            }

            _module = module;
            _androidAssetSelected = true;
            Console.WriteLine(
                $"DorotiGraphite package=SkiaSharp.NativeAssets.Android version={version} abi={abi} apk={containingApk} loaded={loadedPath}"
            );
        }
    }

    public static GraphiteNativeAsset ReadAssetManifest(string manifestPath)
    {
        if (!Path.IsPathFullyQualified(manifestPath))
        {
            throw new InvalidDataException("Official native manifest requires an absolute path.");
        }

        using var json = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var root = json.RootElement;
        return new(
            root.GetProperty("nativePath").GetString()!,
            root.GetProperty("packageId").GetString()!,
            root.GetProperty("version").GetString()!,
            root.GetProperty("rid").GetString()!
        );
    }

    /// <summary>Select the native asset at the specified desktop package path.</summary>
    public static void Configure(GraphiteNativeAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (!Path.IsPathFullyQualified(asset.NativePath))
        {
            throw new InvalidDataException("Official native asset requires an absolute path.");
        }

        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException(
                "This official native file loader is qualified for desktop dynamic libraries only."
            );
        }

        var rid = OperatingSystem.IsWindows() ? "win-x64" : "linux-x64";
        var package = OperatingSystem.IsWindows()
            ? "SkiaSharp.NativeAssets.Win32"
            : "SkiaSharp.NativeAssets.Linux";
        if (
            RuntimeInformation.ProcessArchitecture != Architecture.X64
            || asset.Rid != rid
            || !asset.PackageId.Equals(package, StringComparison.OrdinalIgnoreCase)
        )
        {
            throw new InvalidDataException(
                "Official Graphite package/RID does not match the process."
            );
        }

        if (asset.Version.Split('-', 2)[0] != GetManagedVersion().Split('-', 2)[0])
        {
            throw new InvalidDataException(
                "Official Graphite managed/native base versions differ."
            );
        }

        var path = Path.GetFullPath(asset.NativePath);
        var normalized = asset with { NativePath = path, PackageId = package };
        lock (Gate)
        {
            if (_module != 0)
            {
                if (_selectedAsset != normalized)
                {
                    throw new InvalidOperationException(
                        "A different Skia asset was already selected for this process."
                    );
                }

                return;
            }
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule loaded in process.Modules)
            {
                if (
                    loaded.ModuleName
                    is "libSkiaSharp.dll"
                        or "libSkiaSharp.so"
                        or "libDorotiGraphite.dll"
                        or "libDorotiGraphite.so"
                )
                {
                    if (
                        !Path.GetFullPath(loaded.FileName)
                            .Equals(
                                path,
                                OperatingSystem.IsWindows()
                                    ? StringComparison.OrdinalIgnoreCase
                                    : StringComparison.Ordinal
                            )
                    )
                    {
                        throw new InvalidOperationException(
                            "Another Skia module was loaded before official asset selection."
                        );
                    }
                }
            }

            var module = NativeLibrary.Load(path);
            var loadedPath = path;
            try
            {
                var backendExport = RequireVulkanBackend(module);
                if (OperatingSystem.IsLinux())
                {
                    if (DlAddressLinux(backendExport, out var location) == 0)
                    {
                        throw new InvalidDataException("Cannot identify the loaded Linux Skia module.");
                    }

                    loadedPath = Marshal.PtrToStringUTF8(location.FileName)!;
                    if (!Path.GetFullPath(loadedPath).Equals(path, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException(
                            "Linux loaded Skia outside the selected package path: " + loadedPath
                        );
                    }
                }

                NativeLibrary.SetDllImportResolver(
                    typeof(SKGraphiteContext).Assembly,
                    (library, _, _) => library is "libSkiaSharp" or "libSkiaSharp.dll" or "libSkiaSharp.so"
                        ? module
                        : 0
                );
            }
            catch
            {
                NativeLibrary.Free(module);
                throw;
            }

            _module = module;
            _selectedAsset = normalized; // Module and resolver remain live through process exit.
            if (OperatingSystem.IsLinux())
            {
                Console.WriteLine(
                    $"DorotiGraphite package={package} version={asset.Version} rid={rid} loaded={loadedPath}"
                );
            }
        }
    }

    // Inspect the selected module directly before committing the process-wide P/Invoke resolver.
    private static nint RequireVulkanBackend(nint module)
    {
        if (NativeLibrary.TryGetExport(module, "doroti_graphite_interop_version", out _))
        {
            throw new InvalidDataException("A custom Graphite ABI library was loaded.");
        }

        var minimum = SkiaSharpVersion.NativeMinimum;
        var getMilestone = (delegate* unmanaged[Cdecl]<int>)
            NativeLibrary.GetExport(module, "sk_version_get_milestone");
        var getIncrement = (delegate* unmanaged[Cdecl]<int>)
            NativeLibrary.GetExport(module, "sk_version_get_increment");
        var milestone = getMilestone();
        var increment = getIncrement();
        if (milestone != minimum.Major || increment < minimum.Minor)
        {
            throw new InvalidDataException(
                $"Skia native API {milestone}.{increment} is incompatible with managed API {minimum}."
            );
        }

        var backendExport = NativeLibrary.GetExport(module, "sk_graphite_backend_is_available");
        var available = (delegate* unmanaged[Cdecl]<int, byte>)backendExport;
        if (available((int)SKGraphiteBackend.Vulkan) == 0)
        {
            throw new PlatformNotSupportedException("The Skia native library lacks Graphite Vulkan.");
        }

        return backendExport;
    }

    /// <summary>Select the packaged desktop asset before creating a Skia object.</summary>
    public static void Configure() => Configure(GetPackagedAsset());
}
