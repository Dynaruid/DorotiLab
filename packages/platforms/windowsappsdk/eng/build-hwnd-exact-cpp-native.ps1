#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateSet('Build', 'Rebuild')]
    [string] $Target = 'Build',
    [string] $AssetsFile
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$timeoutMilliseconds = 20 * 60 * 1000
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..\..')).Path
$projectPath = Join-Path $repoRoot 'packages\platforms\windowsappsdk\native\Doroti.Host.WindowsAppSdk.Native.vcxproj'
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) { throw "vswhere.exe is missing: $vswhere" }
$msbuild = @(& $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe')[0]
if ([string]::IsNullOrWhiteSpace($msbuild)) { throw 'MSBuild.exe was not found.' }

[xml] $nativeVersions = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $projectPath) 'Doroti.NativeVersions.props') -Raw
$versions = $nativeVersions.Project.PropertyGroup
$sdkVersion = [string] $versions.DorotiNativeWindowsSdkVersion
$cppWinRt = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin\$sdkVersion\x64\cppwinrt.exe"
if (!$AssetsFile) {
    $package = Join-Path $PSScriptRoot '../Doroti.Target.Windows.WindowsAppSdk.win-x64/Doroti.Target.Windows.WindowsAppSdk.win-x64.csproj'
    $AssetsFile = (& dotnet msbuild $package -nologo -getProperty:ProjectAssetsFile).Trim()
    if ($LASTEXITCODE) { throw 'Cannot evaluate the Windows target assets path.' }
    if (!(Test-Path -LiteralPath $AssetsFile)) {
        & dotnet restore $package
        if ($LASTEXITCODE) { throw 'Cannot restore the Windows target dependencies.' }
    }
}
$assets = Get-Content -LiteralPath $AssetsFile -Raw | ConvertFrom-Json -AsHashtable
function Resolve-Package([string] $Id) {
    $keys = @($assets.libraries.Keys | Where-Object { $_.StartsWith("$Id/", [StringComparison]::OrdinalIgnoreCase) })
    if ($keys.Count -ne 1) { throw "Expected one resolved $Id in $AssetsFile." }
    foreach ($folder in $assets.packageFolders.Keys) {
        $path = Join-Path $folder $assets.libraries[$keys[0]].path
        if (Test-Path -LiteralPath $path -PathType Container) { return $path }
    }
    throw "Resolved package $($keys[0]) was not found in the restore package folders."
}
$interactiveRoot = Resolve-Package 'Microsoft.WindowsAppSDK.InteractiveExperiences'
$metadataRoot = Join-Path $interactiveRoot 'metadata\10.0.18362.0'
$foundationRoot = Resolve-Package 'Microsoft.WindowsAppSDK.Foundation'
$runtimeRoot = Resolve-Package 'Microsoft.WindowsAppSDK.Runtime'
if (-not (Test-Path -LiteralPath $cppWinRt)) { throw "Pinned C++/WinRT tool is missing: $cppWinRt" }
$arguments = @(
    $projectPath,
    "/t:$Target",
    '/m',
    '/nologo',
    '/v:minimal',
    '/p:Configuration=Release',
    '/p:Platform=x64',
    "/p:CppWinRTExe=$cppWinRt",
    "/p:CppWinRTSdkMetadata=$(Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\UnionMetadata\$sdkVersion\Windows.winmd")",
    "/p:MicrosoftUiWinmd=$(Join-Path $metadataRoot 'Microsoft.UI.winmd')",
    "/p:MicrosoftFoundationWinmd=$(Join-Path $metadataRoot 'Microsoft.Foundation.winmd')",
    "/p:MicrosoftGraphicsWinmd=$(Join-Path $metadataRoot 'Microsoft.Graphics.winmd')",
    "/p:InteractiveExperiencesInclude=$(Join-Path $interactiveRoot 'include')",
    "/p:FoundationInclude=$(Join-Path $foundationRoot 'include')",
    "/p:RuntimeInclude=$(Join-Path $runtimeRoot 'include')",
    "/p:FoundationLib=$(Join-Path $foundationRoot 'lib\native\x64')"
)

$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = $msbuild
$start.UseShellExecute = $false
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
# dotnet watch's build host exports SDK MSBuild paths. The separate Visual Studio
# C++ build must resolve its own toolset, not dotnet/sdk/.../Microsoft/VC.
foreach ($name in @('MSBUILD_EXE_PATH', 'MSBuildExtensionsPath', 'MSBuildSDKsPath')) {
    [void] $start.Environment.Remove($name)
}
foreach ($argument in $arguments) { [void] $start.ArgumentList.Add($argument) }
$process = [Diagnostics.Process]::new()
$process.StartInfo = $start
if (-not $process.Start()) { throw 'Native host build failed to start.' }
$stdoutTask = $process.StandardOutput.ReadToEndAsync()
$stderrTask = $process.StandardError.ReadToEndAsync()
if (-not $process.WaitForExit($timeoutMilliseconds)) {
    $process.Kill($true)
    throw 'Native host build exceeded the 20-minute timeout.'
}
$stdout = $stdoutTask.GetAwaiter().GetResult()
$stderr = $stderrTask.GetAwaiter().GetResult()
if (-not [string]::IsNullOrWhiteSpace($stdout)) { Write-Host $stdout.TrimEnd() }
if (-not [string]::IsNullOrWhiteSpace($stderr)) { Write-Host $stderr.TrimEnd() }
if ($process.ExitCode -ne 0) { throw "Native host build failed with exit code $($process.ExitCode)." }

$binary = Join-Path $repoRoot 'packages\platforms\windowsappsdk\native\bin\Release\x64\doroti_windows_appsdk_host_v1.dll'
$bootstrap = Join-Path $foundationRoot 'runtimes\win-x64\native\Microsoft.WindowsAppRuntime.Bootstrap.dll'
if (-not (Test-Path -LiteralPath $binary -PathType Leaf)) { throw "Native host binary is missing: $binary" }
if (-not (Test-Path -LiteralPath $bootstrap -PathType Leaf)) { throw "Windows App Runtime bootstrap DLL is missing: $bootstrap" }
Copy-Item -LiteralPath $bootstrap -Destination (Join-Path (Split-Path -Parent $binary) 'Microsoft.WindowsAppRuntime.Bootstrap.dll') -Force
Write-Host "nativeBinary=$binary"
Write-Host "sha256=$((Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant())"
Write-Host "architecture=x64"
Write-Host "windowsSdk=$sdkVersion"
Write-Host "cppWinRT=$cppWinRt"
