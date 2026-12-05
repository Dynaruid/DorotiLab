#requires -Version 7.0
<#
.SYNOPSIS
Publish a Doroti app in Release and start the existing anonymous HTTPS tunnel.
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1 -OpenBrowser
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1 -App ./samples/DorotiCupertinoApp2 -OpenBrowser
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1 stop
.NOTES
Requires Docker Desktop (Linux containers), Python for publishing, and the Doroti .NET/WASM SDK.
Press Ctrl+C in the preview terminal to stop sharing and remove the containers.
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('start', 'stop', 'url', 'status', 'logs')]
    [string] $Command = 'start',

    [string] $App = './samples/DorotiTestbedApp',

    [switch] $SkipPublish,

    [ValidateRange(15, 600)]
    [int] $TimeoutSeconds = 120,

    [switch] $OpenBrowser
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$tunnelScript = Join-Path $repositoryRoot 'helpers/deploy-helper/deploy-tunnel.ps1'
& $tunnelScript @PSBoundParameters -ReleaseSample
