<#
.SYNOPSIS
Publish a Doroti Web sample for localhost, a Cloudflare Quick Tunnel, an ngrok tunnel, or build output only.
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Carousel
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Carousel -DotnetVersion 11
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Testbed -Mode Mono -Port 5192
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Testbed -WebAction tunnel
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-web.ps1 -App Sample2 -WebAction ngrok
#>
[CmdletBinding()]
param(
    [ValidateSet('Sample2', 'Testbed', 'Carousel', 'Gem')][string]$App,
    [ValidateSet(10, 11)][int]$DotnetVersion = 10,
    [ValidateSet('Mono', 'MonoAot')][string]$Mode,
    [ValidateSet('Debug', 'Release')][string]$Configuration,
    [ValidateSet('localhost', 'tunnel', 'ngrok', 'build')][string]$WebAction,
    [ValidateSet('threaded', 'compatible', 'auto')][string]$WebExecutionMode,
    [ValidateRange(0, 65535)][int]$Port,
    [switch]$NoLaunch,
    [switch]$List,
    [switch]$DryRun,
    [string]$DotnetPath = 'dotnet',
    [switch]$Help
)
& (Join-Path $PSScriptRoot 'deploy.ps1') -Platform web @PSBoundParameters
exit $LASTEXITCODE
