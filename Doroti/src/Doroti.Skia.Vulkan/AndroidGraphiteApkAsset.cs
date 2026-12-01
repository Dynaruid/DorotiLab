using System.IO.Compression;

namespace Doroti.Skia.Vulkan;

/// <summary>Checks the installed base/split APK set before loading an Android native asset.</summary>
internal static class AndroidGraphiteApkAsset
{
    internal static string FindContainingApk(
        string baseApkPath,
        IEnumerable<string>? splitApkPaths,
        string abi
    )
    {
        var paths = new[] { baseApkPath }
            .Concat(splitApkPaths ?? [])
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.Ordinal);
        var entryName = $"lib/{abi}/libSkiaSharp.so";
        string? containingApk = null;
        foreach (var path in paths)
        {
            using var apk = ZipFile.OpenRead(path);
            foreach (var entry in apk.Entries)
            {
                if (entry.FullName != entryName)
                {
                    continue;
                }

                if (containingApk is not null)
                {
                    throw new InvalidDataException(
                        "Installed APKs contain more than one Skia library for this ABI."
                    );
                }

                containingApk = path;
            }
        }
        return containingApk
            ?? throw new InvalidDataException(
                "Installed APKs must contain exactly one Skia library for this ABI."
            );
    }

    internal static bool MatchesLoadPath(
        string loadedPath,
        string containingApk,
        string abi,
        string extractedPath
    ) =>
        loadedPath == extractedPath
        || loadedPath == containingApk + "!/lib/" + abi + "/libSkiaSharp.so";
}
