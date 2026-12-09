[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $PublishDirectory,
    [Parameter(Mandatory)][string] $Executable,
    [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9.-]{3,50}$')][string] $Identity,
    [Parameter(Mandatory)][version] $Version,
    [Parameter(Mandatory)][string] $Output,
    [string] $Publisher = 'CN=Doroti Local Candidate',
    [string] $DisplayName = 'Doroti Material',
    [string] $MakeAppx
)
$ErrorActionPreference = 'Stop'
$publish = (Resolve-Path -LiteralPath $PublishDirectory).Path
if ([IO.Path]::GetFileName($Executable) -ne $Executable -or !(Test-Path -LiteralPath (Join-Path $publish $Executable) -PathType Leaf)) {
    throw 'Select an executable in the publish directory.'
}
if (!$MakeAppx) {
    [xml] $pins = Get-Content -Raw (Join-Path $PSScriptRoot '../../packages/platforms/windowsappsdk/native/Doroti.NativeVersions.props')
    $MakeAppx = Join-Path ${env:ProgramFiles(x86)} "Windows Kits/10/bin/$($pins.Project.PropertyGroup.DorotiNativeWindowsSdkVersion)/x64/makeappx.exe"
}
$outputPath = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $outputPath) { throw 'Bundle output already exists.' }
$work = (New-TemporaryFile).FullName
Remove-Item -LiteralPath $work
[IO.Directory]::CreateDirectory($work) | Out-Null
try {
    $escape = { param($value) [Security.SecurityElement]::Escape($value) }
    $manifest = @"
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
 xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
 xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities" IgnorableNamespaces="uap rescap">
 <Identity Name="$Identity" Publisher="$(& $escape $Publisher)" Version="$($Version.ToString(4))" ProcessorArchitecture="x64" />
 <Properties><DisplayName>$(& $escape $DisplayName)</DisplayName><PublisherDisplayName>Doroti</PublisherDisplayName><Logo>DorotiAssets\store.png</Logo></Properties>
 <Dependencies><TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0" /></Dependencies>
 <Resources><Resource Language="en-us" /></Resources>
 <Applications><Application Id="App" Executable="$(& $escape $Executable)" EntryPoint="Windows.FullTrustApplication">
 <uap:VisualElements DisplayName="$(& $escape $DisplayName)" Description="$(& $escape $DisplayName)" BackgroundColor="transparent"
 Square150x150Logo="DorotiAssets\medium.png" Square44x44Logo="DorotiAssets\small.png" /></Application></Applications>
 <Capabilities><rescap:Capability Name="runFullTrust" /></Capabilities>
</Package>
"@
    $manifestPath = Join-Path $work 'AppxManifest.xml'
    [IO.File]::WriteAllText($manifestPath, $manifest)
    $mapping = [Collections.Generic.List[string]]::new()
    $mapping.Add('[Files]')
    $mapping.Add(('"{0}" "AppxManifest.xml"' -f $manifestPath))
    Add-Type -AssemblyName System.Drawing
    $icon = [Drawing.Image]::FromFile((Resolve-Path (Join-Path $PSScriptRoot '../../packages/platforms/build/Icons/appicon.png')))
    try {
        foreach ($asset in @{store=50; medium=150; small=44}.GetEnumerator()) {
            $name = $asset.Key + '.png'
            $path = Join-Path $work $name
            $bitmap = [Drawing.Bitmap]::new($icon, $asset.Value, $asset.Value)
            try { $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
            $mapping.Add(('"{0}" "DorotiAssets\{1}"' -f $path, $name))
        }
    } finally { $icon.Dispose() }
    foreach ($file in Get-ChildItem -File -Recurse -LiteralPath $publish) {
        $relative = [IO.Path]::GetRelativePath($publish, $file.FullName)
        if ($relative -in 'AppxManifest.xml','AppxBlockMap.xml','AppxSignature.p7x','[Content_Types].xml' -or $file.Extension -eq '.pdb') { continue }
        $mapping.Add(('"{0}" "{1}"' -f $file.FullName, $relative))
    }
    $mapPath = Join-Path $work 'files.txt'
    [IO.File]::WriteAllLines($mapPath, $mapping)
    $package = Join-Path $work 'candidate.msix'
    & $MakeAppx pack /f $mapPath /p $package /no /v
    if ($LASTEXITCODE) { throw "MakeAppx failed with exit code $LASTEXITCODE" }
    [IO.File]::Move($package, $outputPath)
} finally {
    $resolvedWork = [IO.Path]::GetFullPath($work)
    if ([IO.Path]::GetDirectoryName($resolvedWork) -eq [IO.Path]::GetTempPath().TrimEnd('\','/')) {
        Remove-Item -Recurse -LiteralPath $resolvedWork -Force
    }
}
