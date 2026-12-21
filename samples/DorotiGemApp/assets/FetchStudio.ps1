# Fetches a studio panorama from polyhaven.com (CC0) into this folder, where the
# build finds it and bakes it into studio.bin. The panoramas are not kept in the
# repository: studio.bin, the small map baked from one, is. Fetch one only to
# bake the map again, after changing BakeStudio.cs or its parameters in the
# project file, then commit the new studio.bin.
#
#   pwsh samples/DorotiGemApp/assets/FetchStudio.ps1
#   pwsh samples/DorotiGemApp/assets/FetchStudio.ps1 -Name photo_studio_loft_hall
#
# Only brown_photostudio_02 is baked by default. Another one is baked with
# dotnet build -p:StudioPanorama=samples/DorotiGemApp/assets/<name>_2k.hdr.
param(
    [string]$Name = 'brown_photostudio_02',
    [string]$Resolution = '2k'
)
$ErrorActionPreference = 'Stop'

# The panoramas the studio has been tried with, so a changed file is noticed.
$known = @{
    'brown_photostudio_02_2k.hdr'   = '153CA0CB899575C00F5B23065958D250A0F73E8789C8CF5957CCEA313BAF2BB6'
    'photo_studio_loft_hall_2k.hdr' = '2EADABFCE70A1F27D958AA18B2572D75883F9964F4656C10E706A44CAFE129D0'
}

$file = "${Name}_${Resolution}.hdr"
$target = Join-Path $PSScriptRoot $file
$expected = $known[$file]

if ((Test-Path $target) -and $expected -and (Get-FileHash $target -Algorithm SHA256).Hash -eq $expected) {
    Write-Host "$file is already here."
    return
}

$url = "https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/$Resolution/$file"
$partial = "$target.part"
Write-Host "Fetching $url"
try {
    Invoke-WebRequest -Uri $url -OutFile $partial
    $hash = (Get-FileHash $partial -Algorithm SHA256).Hash
    if ($expected -and $hash -ne $expected) {
        throw "$file does not match: expected SHA256 $expected, got $hash."
    }
    Move-Item -Force $partial $target
}
finally {
    if (Test-Path $partial) { Remove-Item -Force $partial }
}
if (-not $expected) { Write-Host "SHA256 $hash; add it to `$known to keep it." }
Write-Host "Saved $target"
