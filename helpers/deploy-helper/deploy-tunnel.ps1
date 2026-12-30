#requires -Version 7.0
<#
.SYNOPSIS
Run the deploy helper's public HTTPS tunnel until Ctrl+C, or manage a running preview.
The tunnel is a Cloudflare Quick Tunnel, or with -Provider ngrok an ngrok tunnel, which
needs the authtoken of an ngrok account: NGROK_AUTHTOKEN in helpers/deploy-helper/tunnel/.env,
a copy of .env.example there.
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 start -Provider ngrok
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 status
.EXAMPLE
pwsh -NoProfile -File ./helpers/deploy-helper/deploy-tunnel.ps1 stop
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('start', 'stop', 'url', 'status', 'logs', 'validate')]
    [string] $Command = 'start',

    # Which tunnel start opens. The other commands find the one that is running.
    [ValidateSet('cloudflared', 'ngrok')]
    [string] $Provider = 'cloudflared',

    [switch] $SkipPublish,

    [switch] $Obfuscate,

    [switch] $DisableAot,

    [ValidateSet('threaded', 'compatible', 'auto')]
    [string] $ExecutionMode = 'threaded',

    [string] $App = './samples/DorotiTestbedApp',

    [string] $PublishRoot,
    [ValidateRange(0, 65535)]
    [int] $Port,

    # Cloudflare can take long to register a new Quick Tunnel name: 5 to over 10 minutes on 2026-12-30.
    [ValidateRange(15, 3600)]
    [int] $TimeoutSeconds = 1800,

    [switch] $OpenBrowser,

    [Parameter(DontShow)]
    [switch] $CallerOwnsLock,

    [Parameter(DontShow)]
    [switch] $ReleaseSample
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
# VS Code terminals report "c:\..."; MSBuild treats any case change in a project
# path as a new path and recompiles every library. Use the casing stored on disk.
function ConvertTo-CanonicalCase([string] $Path) {
    if (-not $IsWindows) { return $Path }
    $item = [IO.DirectoryInfo]::new($Path)
    $names = [Collections.Generic.List[string]]::new()
    while ($item.Parent) {
        $match = @($item.Parent.EnumerateFileSystemInfos($item.Name))[0]
        $names.Insert(0, $(if ($match) { $match.Name } else { $item.Name }))
        $item = $item.Parent
    }
    $root = $item.FullName
    if ($root -match '^[a-zA-Z]:') { $root = $root.Substring(0, 1).ToUpperInvariant() + $root.Substring(1) }
    return [IO.Path]::Combine([string[]](@($root) + $names))
}
$repositoryRoot = ConvertTo-CanonicalCase ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..')))
$composeDirectory = Join-Path $PSScriptRoot 'tunnel'
$composePath = Join-Path $composeDirectory 'compose.yaml'
$urlPath = Join-Path $composeDirectory 'generated-url.txt'
# Each tunnel is a Compose service of the same name. LogUrl finds the public URL in its log.
# ngrok answers a browser's first visit with a warning page unless the request carries the header.
$tunnels = [ordered]@{
    cloudflared = @{
        Name = 'Cloudflare Quick Tunnel'
        LogUrl = 'https://[a-zA-Z0-9-]+\.trycloudflare\.com'
        Url = '\Ahttps://[a-z0-9-]+\.trycloudflare\.com/?\z'
        Headers = @{}
    }
    ngrok = @{
        Name = 'ngrok tunnel'
        LogUrl = '(?<=msg="started tunnel"[^\n]*\burl=)https://[a-zA-Z0-9-]+(?:\.[a-zA-Z0-9-]+)+'
        Url = '\Ahttps://[a-z0-9-]+(\.[a-z0-9-]+)+/?\z'
        Headers = @{ 'ngrok-skip-browser-warning' = '1' }
    }
}
$tunnel = $tunnels[$Provider]
$previewPort = if ($PSBoundParameters.ContainsKey('Port')) { $Port.ToString([Globalization.CultureInfo]::InvariantCulture) }
$appRoot = ConvertTo-CanonicalCase $(if ([IO.Path]::IsPathFullyQualified($App)) {
    [IO.Path]::GetFullPath($App)
} else {
    [IO.Path]::GetFullPath((Join-Path $repositoryRoot $App))
})
$webRoot = if ($PublishRoot) { [IO.Path]::GetFullPath($PublishRoot, $PWD.ProviderPath) } else { Join-Path $appRoot 'web/bin/Release/net10.0/publish/wwwroot' }
if ([IO.Path]::GetFileName($webRoot.TrimEnd('\', '/')) -ne 'wwwroot') { throw 'PublishRoot must name a published wwwroot directory.' }

function Get-PublishedRuntimeRoots {
    foreach ($asset in @('index.html', 'doroti_bootstrap.js', 'doroti.runtime-profile.json', '_content/Doroti.Host.Web/doroti.loader.js', '_content/Doroti.Host.Web/doroti.raster.worker.js')) {
        if (-not (Test-Path -LiteralPath (Join-Path $webRoot $asset) -PathType Leaf)) { throw "Missing published asset: $asset" }
    }
    $profile = Get-Content -LiteralPath (Join-Path $webRoot 'doroti.runtime-profile.json') -Raw | ConvertFrom-Json
    $roots = if ($profile.schemaVersion -eq 2) {
        if ($profile.hostContract -ne 'doroti.web.execution/v1' -or @($profile.variants.PSObject.Properties).Count -ne 2) { throw 'Expected both dual runtime variants.' }
        if (Test-Path -LiteralPath (Join-Path $webRoot '_framework')) { throw 'Dual deployment must not contain a root framework.' }
        foreach ($mode in @('threaded', 'compatible')) {
            $variant = $profile.variants.$mode
            $prefix = "runtimes/$mode/"
            if ($null -eq $variant -or $variant.threads -isnot [bool] -or $variant.threads -ne ($mode -eq 'threaded') -or
                $variant.profileUrl -ne "${prefix}doroti.runtime-profile.json" -or $variant.loaderUrl -notmatch "^${prefix}_framework/dotnet(\.[a-zA-Z0-9_-]+)?\.js$" -or
                $variant.loaderUrl -match '/dotnet\.(native|runtime)') { throw "Invalid runtime variant: $mode" }
            $child = Get-Content -LiteralPath (Join-Path $webRoot $variant.profileUrl) -Raw | ConvertFrom-Json
            foreach ($field in @('buildId', 'runtimeContract', 'runtimeVersion')) {
                if (-not $profile.$field -or $child.$field -ne $profile.$field) { throw "Runtime variant $mode differs: $field" }
            }
            if ($child.schemaVersion -ne 1 -or $child.threads -isnot [bool] -or $child.threads -ne $variant.threads) { throw "Invalid runtime profile: $mode" }
            if (($child.provenance | ConvertTo-Json -Compress -Depth 8) -ne ($profile.provenance | ConvertTo-Json -Compress -Depth 8)) { throw "Runtime variant toolchain differs: $mode" }
            @{ Relative = "${prefix}_framework"; Threads = $variant.threads; Contract = $child.runtimeContract; Loader = [IO.Path]::GetFileName($variant.loaderUrl) }
        }
    } elseif ($profile.schemaVersion -eq 1 -and $profile.threads -is [bool]) {
        $html = Get-Content -LiteralPath (Join-Path $webRoot 'index.html') -Raw
        $loaders = @(
            foreach ($match in [regex]::Matches($html, '<script\b[^>]*type\s*=\s*["'']importmap["''][^>]*>(.*?)</script>', 'IgnoreCase,Singleline')) {
                $map = $match.Groups[1].Value | ConvertFrom-Json
                foreach ($key in @('./_framework/dotnet.js', '/_framework/dotnet.js', '_framework/dotnet.js')) {
                    $mapped = $map.imports.PSObject.Properties[$key].Value
                    if ($mapped) {
                        if ($mapped -notmatch '^(\./|/)?_framework/(dotnet(\.[a-zA-Z0-9_-]+)?\.js)$') { throw 'Invalid dotnet loader import mapping.' }
                        $Matches[2]
                    }
                }
            }
        ) | Select-Object -Unique
        if (-not $loaders -and (Test-Path -LiteralPath (Join-Path $webRoot '_framework/dotnet.js'))) { $loaders = @('dotnet.js') }
        if (@($loaders).Count -ne 1) { throw 'Missing or ambiguous dotnet loader mapping.' }
        @{ Relative = '_framework'; Threads = $profile.threads; Contract = $profile.runtimeContract; Loader = @($loaders)[0] }
    } else { throw 'Unsupported runtime profile.' }
    foreach ($runtimeRoot in $roots) {
        if ($runtimeRoot.Contract -notin @('mono-10', 'mono-11', $null)) { throw 'Unsupported runtime contract.' }
        $assets = @(@{ Name = $runtimeRoot.Loader; Mime = 'application/javascript' })
        foreach ($pattern in @('dotnet.native*.wasm', 'dotnet.native*.js', 'dotnet.runtime*.js')) {
            $files = @(Get-ChildItem -LiteralPath (Join-Path $webRoot $runtimeRoot.Relative) -Filter $pattern -File)
            if (-not $files.Count) { throw "Missing runtime asset: $pattern" }
            $assets += @{ Name = $files[0].Name; Mime = $(if ($pattern.EndsWith('.wasm')) { 'application/wasm' } else { 'application/javascript' }) }
        }
        # Mono 11 uses the exact loader entry, rather than a separate worker.mjs.
        if ($runtimeRoot.Threads -and $runtimeRoot.Contract -ne 'mono-11') {
            $worker = Get-ChildItem -LiteralPath (Join-Path $webRoot $runtimeRoot.Relative) -Filter 'dotnet.native.worker*.mjs' -File | Select-Object -First 1
            if (-not $worker) { throw 'Missing Mono 10 pthread worker asset.' }
            $assets += @{ Name = $worker.Name; Mime = 'application/javascript' }
        }
        foreach ($asset in $assets) {
            if (-not (Test-Path -LiteralPath (Join-Path $webRoot "$($runtimeRoot.Relative)/$($asset.Name)") -PathType Leaf)) { throw "Missing runtime asset: $($asset.Name)" }
        }
        $runtimeRoot.Assets = $assets
        $runtimeRoot
    }
}

function Invoke-Compose {
    param([switch] $AsProcess)
    $previousWebRoot = $env:DOROTI_PREVIEW_WEBROOT
    $previousPort = $env:DOROTI_PREVIEW_PORT
    try {
        $env:DOROTI_PREVIEW_WEBROOT = $webRoot.Replace('\', '/')
        if ($null -ne $previewPort) { $env:DOROTI_PREVIEW_PORT = $previewPort }
        # Every tunnel's profile is on, so that ps, logs and down see whichever one runs.
        $composeArgs = @('compose', '--project-name', 'doroti-web-tunnel', '--project-directory', $composeDirectory, '-f', $composePath) +
            @($tunnels.Keys | ForEach-Object { '--profile'; $_ }) + $args
        if ($AsProcess) {
            $info = [Diagnostics.ProcessStartInfo]::new('docker')
            $info.UseShellExecute = $false
            $info.WorkingDirectory = $composeDirectory
            # Keep the URL visible. Container output is available through the logs command.
            $info.RedirectStandardOutput = $true
            foreach ($argument in $composeArgs) { $info.ArgumentList.Add($argument) }
            $process = [Diagnostics.Process]::Start($info)
            $process.BeginOutputReadLine()
            return $process
        }
        & docker @composeArgs
        if ($LASTEXITCODE -ne 0) {
            throw "Docker Compose failed (exit $LASTEXITCODE): $args"
        }
    }
    finally {
        $env:DOROTI_PREVIEW_WEBROOT = $previousWebRoot
        $env:DOROTI_PREVIEW_PORT = $previousPort
    }
}

# Compose gives the ngrok container the token of the shell or, failing that, of .env beside compose.yaml.
function Test-NgrokToken {
    if (-not [string]::IsNullOrWhiteSpace($env:NGROK_AUTHTOKEN)) { return $true }
    $settings = Join-Path $composeDirectory '.env'
    return (Test-Path -LiteralPath $settings -PathType Leaf) -and
        [bool](Select-String -LiteralPath $settings -Pattern '^\s*NGROK_AUTHTOKEN\s*=\s*["'']?[^\s"''#]' -Quiet)
}

function Get-TunnelUrl {
    foreach ($service in $tunnels.Keys) {
        if (-not (Invoke-Compose ps --status running -q $service)) { continue }
        $log = (Invoke-Compose logs --no-color $service) -join "`n"
        $urls = [regex]::Matches($log, $tunnels[$service].LogUrl)
        if ($urls.Count -gt 0) { return $urls[$urls.Count - 1].Value }
    }
    return $null
}

function Stop-Tunnel {
    Invoke-Compose down
    Remove-Item -LiteralPath $urlPath -ErrorAction SilentlyContinue
}

function Show-TunnelUrl([string] $Url) {
    if (-not ($tunnels.Values | Where-Object { $Url -match $_.Url })) { throw 'Invalid tunnel URL.' }
    Write-Host "Doroti HTTPS: $Url"
    Write-Host "URL file: $urlPath"
    if ($ReleaseSample) {
        $Url = $Url.TrimEnd('/') + '/'
        if ((Split-Path -Leaf $appRoot.TrimEnd('\', '/')) -eq 'DorotiTestbedApp') {
            $Url += '?dorotiTestbedMode=sample'
        }
        Write-Host "Doroti Release sample: $Url" -ForegroundColor Green
    }
    if ($OpenBrowser) {
        try { Start-Process -FilePath $Url }
        catch { Write-Warning "Could not open the browser. Open the HTTPS URL manually. $($_.Exception.Message)" }
    }
}

if ($SkipPublish -and $Command -ne 'start') {
    throw '-SkipPublish is supported only by start.'
}
if (($Obfuscate -or $DisableAot) -and ($Command -ne 'start' -or $SkipPublish)) {
    throw '-Obfuscate and -DisableAot require start without -SkipPublish so the selected build settings are applied.'
}
if ($OpenBrowser -and $Command -notin @('start', 'url')) {
    throw '-OpenBrowser is supported only by start or url.'
}

function Start-Tunnel {
    if (-not $SkipPublish) {
        if (-not (Test-Path -LiteralPath (Join-Path $appRoot 'doroti-workspace.json') -PathType Leaf)) {
            throw "Missing Doroti workspace: $appRoot"
        }
        $workspace = Get-Content -LiteralPath (Join-Path $appRoot 'doroti-workspace.json') -Raw | ConvertFrom-Json
        $webPlatform = $workspace.platforms.web
        $webRunner = if ($webPlatform -is [string]) { $webPlatform } else { $webPlatform.runner }
        if ([string]::IsNullOrWhiteSpace($webRunner)) {
            throw "Workspace has no web runner: $appRoot"
        }
        $webProject = Join-Path $appRoot $webRunner
        if (-not (Test-Path -LiteralPath $webProject -PathType Leaf)) {
            throw "Missing web runner: $webProject"
        }
    }
    # Check the token and Docker before spending time publishing the app.
    if ($Provider -eq 'ngrok' -and -not (Test-NgrokToken)) {
        throw "The ngrok tunnel needs NGROK_AUTHTOKEN. Copy $(Join-Path $composeDirectory '.env.example') to .env beside it and put the authtoken from https://dashboard.ngrok.com/get-started/your-authtoken there."
    }
    & docker info --format '{{.ServerVersion}}'
    if ($LASTEXITCODE -ne 0) { throw 'Start Docker Desktop with Linux containers first.' }
    Invoke-Compose version

    if (-not $SkipPublish) {
        # Stop an older preview before overwriting its mounted publish files.
        Stop-Tunnel
        Push-Location $repositoryRoot
        try {
            $publishArguments = @('publish', $webProject, '-c', 'Release', '--nologo', '-p:UseSharedCompilation=false', "-p:DorotiWebExecutionMode=$ExecutionMode")
            if ($PublishRoot) { $publishArguments += "-p:PublishDir=$([IO.Path]::GetDirectoryName($webRoot))/" }
            if ($Obfuscate) { $publishArguments += '-p:DorotiObfuscate=true' }
            if ($DisableAot) { $publishArguments += '-p:RunAOTCompilation=false' }
            if ($ReleaseSample) {
                & python (Join-Path $repositoryRoot 'Doroti/eng/run-with-timeout.py') dotnet @publishArguments
            } else {
                & dotnet @publishArguments
            }
            if ($LASTEXITCODE -ne 0) { throw 'Doroti web Release publish failed.' }
        }
        finally { Pop-Location }
    }

    $runtimeRoots = @(Get-PublishedRuntimeRoots)
    if ($SkipPublish -and -not $CallerOwnsLock) { Stop-Tunnel }
    Remove-Item -LiteralPath $urlPath -ErrorAction SilentlyContinue
    $composeProcess = $null
    try {
        $composeProcess = Invoke-Compose -AsProcess up --abort-on-container-exit web $Provider
        $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
        $lastFailure = "Waiting for the URL of the $($tunnel.Name)."
        $verifiedUrl = $null
        $announcedUrl = $null
        $reportAt = [DateTime]::MaxValue
        do {
            if ($composeProcess.HasExited) { throw "Docker Compose exited before the tunnel was ready (exit $($composeProcess.ExitCode))." }
            $url = Get-TunnelUrl
            if ($url) {
                if ($url -ne $announcedUrl) {
                    $announcedUrl = $url
                    $reportAt = [DateTime]::UtcNow.AddSeconds(60)
                    Write-Host "$($tunnel.Name) assigned $url. Waiting up to $TimeoutSeconds seconds for the name to answer; press Ctrl+C to give up."
                }
                try {
                    $response = Invoke-WebRequest -Uri "$url/index.html" -Headers $tunnel.Headers -TimeoutSec 10
                    if ($response.StatusCode -ne 200 -or
                        $response.Content -notmatch 'doroti_bootstrap\.js' -or
                        $response.Headers['Cross-Origin-Opener-Policy'] -notcontains 'same-origin' -or
                        $response.Headers['Cross-Origin-Embedder-Policy'] -notcontains 'require-corp') {
                        throw 'Public response is missing the Doroti page or COOP/COEP headers.'
                    }
                    foreach ($runtimeRoot in $runtimeRoots) {
                        foreach ($runtimeAsset in $runtimeRoot.Assets) {
                            $assetResponse = Invoke-WebRequest -Method Head -Uri "$url/$($runtimeRoot.Relative)/$($runtimeAsset.Name)" -Headers $tunnel.Headers -TimeoutSec 10
                            if ($assetResponse.Headers['Content-Type'] -notcontains $runtimeAsset.Mime -or
                                $assetResponse.Headers['Cross-Origin-Embedder-Policy'] -notcontains 'require-corp') {
                                throw "Incorrect runtime MIME/isolation headers: $($runtimeAsset.Name)"
                            }
                        }
                    }
                    $verifiedUrl = $url
                    break
                }
                catch { $lastFailure = $_.Exception.Message }
                if ([DateTime]::UtcNow -ge $reportAt) {
                    $reportAt = [DateTime]::UtcNow.AddSeconds(60)
                    Write-Host "Still waiting for ${url}: $lastFailure"
                }
            }
            Start-Sleep -Seconds 3
        } while ([DateTime]::UtcNow -lt $deadline)
        if (-not $verifiedUrl) { throw "The $($tunnel.Name) was not ready within $TimeoutSeconds seconds. $lastFailure" }
        [IO.File]::WriteAllText($urlPath, "$verifiedUrl`n")
        Show-TunnelUrl $verifiedUrl
        if ($Provider -eq 'ngrok') { Write-Host 'A free ngrok account shows its warning page on the first visit from a browser; choose Visit Site.' }
        Write-Host 'Press Ctrl+C in this terminal to stop the tunnel and web server.'
        if (-not $composeProcess.HasExited) { Wait-Process -InputObject $composeProcess }
        if ($composeProcess.ExitCode -ne 0) { throw "Docker Compose exited with code $($composeProcess.ExitCode)." }
    }
    catch {
        try { Invoke-Compose logs --no-color --tail 40 }
        catch { Write-Warning $_.Exception.Message }
        throw
    }
    finally {
        try {
            if ($null -ne $composeProcess -and -not $composeProcess.HasExited) {
                $composeProcess.Kill($true)
                $composeProcess.WaitForExit()
            }
        }
        finally {
            if ($null -ne $composeProcess) { $composeProcess.Dispose() }
            Stop-Tunnel
        }
    }
}

$operation = $null
$activeSession = $false
if (-not $CallerOwnsLock -and $Command -in @('start', 'stop', 'url')) {
    $lockPath = Join-Path $composeDirectory 'operation.lock'
    try { $operation = [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [IO.IOException] {
        # Windows sharing/lock violations and Unix EAGAIN/EWOULDBLOCK indicate an active owner.
        if ($Command -eq 'start' -or ($_.Exception.GetBaseException().HResult -band 0xffff) -notin @(11, 32, 33, 35)) {
            throw "Cannot acquire the tunnel lock at ${lockPath}: $($_.Exception.Message)"
        }
        $activeSession = $true
    }
}

try {
    switch ($Command) {
        'validate' { Get-PublishedRuntimeRoots | ConvertTo-Json -Depth 6 }
        'stop' {
            if ($activeSession) {
                # Stop this specific container. Its foreground owner tears down the project under the lock.
                $container = Invoke-Compose ps --status running -q cloudflared ngrok
                $sessionUrl = Get-Content -LiteralPath $urlPath -ErrorAction SilentlyContinue
                if (-not $sessionUrl) { throw 'Tunnel startup or shutdown is in progress. Use Ctrl+C in its terminal.' }
                if ($container) {
                    & docker stop $container
                    if ($LASTEXITCODE -ne 0) { throw 'Could not stop the active tunnel container.' }
                }
                $deadline = [DateTime]::UtcNow.AddSeconds(60)
                while ((Get-Content -LiteralPath $urlPath -ErrorAction SilentlyContinue) -eq $sessionUrl) {
                    if ([DateTime]::UtcNow -ge $deadline) { throw 'Timed out waiting for the tunnel session to shut down.' }
                    Start-Sleep -Milliseconds 500
                }
            } else { Stop-Tunnel }
            Write-Host 'Doroti web and tunnel stopped.'
        }
        'status' { Invoke-Compose ps }
        'logs' { Invoke-Compose logs --follow --tail 100 }
        'url' {
            $url = if ($activeSession) { Get-Content -LiteralPath $urlPath -ErrorAction SilentlyContinue } else { Get-TunnelUrl }
            if (-not $url) {
                if (-not $activeSession) { Remove-Item -LiteralPath $urlPath -ErrorAction SilentlyContinue }
                throw 'No running tunnel URL found. Start a preview with deploy-web.ps1 -WebAction tunnel.'
            }
            if (-not $activeSession) { [IO.File]::WriteAllText($urlPath, "$url`n") }
            Show-TunnelUrl $url
        }
        'start' { Start-Tunnel }
    }
}
finally {
    if ($null -ne $operation) { $operation.Dispose() }
}
