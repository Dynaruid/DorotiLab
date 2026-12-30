#requires -Version 7.0
<#
.SYNOPSIS
Publish a Doroti app in Release and start the existing HTTPS tunnel: an anonymous
Cloudflare Quick Tunnel, or with -Provider ngrok the tunnel of the ngrok account whose
authtoken is NGROK_AUTHTOKEN in helpers/deploy-helper/tunnel/.env (see .env.example there).
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1 -OpenBrowser
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1 -App ./samples/DorotiCupertinoApp2 -OpenBrowser
.EXAMPLE
pwsh -NoProfile -File ./scripts/start-web-release-tunnel.ps1 -App ./samples/DorotiCupertinoApp2 -Provider ngrok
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

    [ValidateSet('cloudflared', 'ngrok')]
    [string] $Provider = 'cloudflared',

    [switch] $SkipPublish,

    [ValidateRange(15, 3600)]
    [int] $TimeoutSeconds = 1800,

    [switch] $OpenBrowser
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$tunnelScript = Join-Path $repositoryRoot 'helpers/deploy-helper/deploy-tunnel.ps1'
& $tunnelScript @PSBoundParameters -ReleaseSample
