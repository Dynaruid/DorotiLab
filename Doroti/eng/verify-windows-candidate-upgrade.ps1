[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $PreviousPackage,
    [Parameter(Mandatory)][string] $CandidatePackage,
    [Parameter(Mandatory)][string] $Report
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Read-Identity([string] $Path) {
    $file = (Resolve-Path -LiteralPath $Path).Path
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    if ($signature.Status -ne 'Valid') { throw "Signature verification failed for $file ($($signature.Status))." }
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $reader = [IO.StreamReader]::new($zip.GetEntry('AppxManifest.xml').Open())
        try { [xml] $manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    } finally { $zip.Dispose() }
    $id = $manifest.Package.Identity
    [pscustomobject]@{ path=$file; name=$id.Name; publisher=$id.Publisher; version=[version]$id.Version
        signingCertificate=$signature.SignerCertificate.Thumbprint; sha256=(Get-FileHash -LiteralPath $file).Hash }
}
$old = Read-Identity $PreviousPackage
$new = Read-Identity $CandidatePackage
if ($old.name -ne $new.name -or $old.publisher -ne $new.publisher -or $old.version -ge $new.version) {
    throw 'The two signed packages must share an identity and have ascending versions.'
}
if (Get-AppxPackage -Name $old.name) { throw "Use a clean Windows user without $($old.name) installed." }
Add-AppxPackage -Path $old.path
$installed = Get-AppxPackage -Name $old.name
if (!$installed -or [version]$installed.Version -ne $old.version) { throw 'Previous version installation failed.' }
$data = Join-Path $env:LOCALAPPDATA "Packages/$($installed.PackageFamilyName)/LocalState"
[IO.Directory]::CreateDirectory($data) | Out-Null
$token = [Guid]::NewGuid().ToString('N')
$marker = Join-Path $data "doroti-upgrade-$token.txt"
try {
    [IO.File]::WriteAllText($marker, $token)
    Add-AppxPackage -Path $new.path
    $upgraded = Get-AppxPackage -Name $new.name
    if ($upgraded.PackageFamilyName -ne $installed.PackageFamilyName -or [version]$upgraded.Version -ne $new.version -or
        [IO.File]::ReadAllText($marker) -ne $token) { throw 'Installed identity, version or user data changed unexpectedly.' }
    @{ previous=$old; candidate=$new; windows=[Environment]::OSVersion.VersionString
       packageFamily=$upgraded.PackageFamilyName; userDataPreserved=$true; verifiedUtc=[DateTime]::UtcNow } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $Report -Encoding utf8
} finally {
    if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker }
}
