# Qualify a generated Material app on Windows

Run this from the repository root with the SDK in `global.json`, the v145 C++ toolset and Windows SDK 10.0.26100.0. The candidate contains the source packages, the installed template checker, a NativeAOT publish directory, a local MSIX and `candidate.json`.

```powershell
python Doroti/eng/release-candidate.py --targets windows --design material --pristine-windows --output Doroti/artifacts/release/windows-material
```

The check creates a Material app outside the checkout, adds a NuGet configuration in its parent, and publishes against an empty package cache. It compares the resolved Windows App SDK components and WebView2 SDK with the Windows provider pins, then compares the published native DLLs with the target package by SHA-256. The WebView2 browser runtime version is a property of the test machine. The sibling `samples/SliverClipProbe` console app exercises rectangular and rounded clipping against the same feed.

## Package and use the file picker

The candidate packs the plugin in `Doroti/src/Doroti.Plugins`. Its `buildTransitive` registration supplies the typed handler, channel, JSON codec and ABI to each supported runner. The handler checks the calling view's file-picker capability and owns selected-file grants until the client disposes them. The client widget and registration travel through the NuGet dependency graph.

From an empty directory outside the checkout, use the generated template and the candidate feed. Replace `$feed` with the absolute path to the candidate's `packages` directory.

```powershell
dotnet new install "$feed/Doroti.Templates.0.4.1-beta.nupkg"
dotnet new doroti-app -n PickerApp --design material --filePicker true
Set-Location PickerApp
dotnet new nugetconfig
dotnet nuget add source $feed --name candidate --configfile NuGet.Config
dotnet run --project windows/PickerApp.Windows.csproj
```

Select **Choose files** and open a file. The page displays its name and length. Cancel the dialog to see the cancellation result. On a host without the registered channel or picker capability, the capability query displays the unsupported result. The same code handles permission denial and disposes each selection. See the generated `src/FilePickerPage.cs`, `NativeFeatures.cs` and `buildTransitive/Doroti.Plugins.targets` for the consumer, handler and package registration.

## Verify an installer upgrade

The local candidate MSIX is unsigned. For a release, sign both MSIX versions with a certificate trusted by the clean test environment. The publisher and package identity must match and the four-part MSIX version must increase. Use an isolated Windows user with neither version installed.

```powershell
pwsh -File Doroti/eng/verify-windows-candidate-upgrade.ps1 -PreviousPackage previous.msix -CandidatePackage candidate.msix -Report upgrade.json
```

This verifies both signatures, installs the previous version, writes a unique file under its LocalState, installs the candidate and checks the package family, version and file contents. The upgraded app stays installed for launch testing.
