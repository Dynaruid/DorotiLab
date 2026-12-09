[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $DefaultExecutable,
    [Parameter(Mandatory)][string] $ShapedExecutable,
    [Parameter(Mandatory)][string] $Output
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
$rows = @()
$label = [Windows.Automation.PropertyCondition]::new(
    [Windows.Automation.AutomationElement]::NameProperty, 'Framework input after native views')
foreach ($repeat in 1..3) {
    $order = if ($repeat % 2) { 'default','shaped' } else { 'shaped','default' }
    foreach ($profile in $order) {
        $file = if ($profile -eq 'default') { $DefaultExecutable } else { $ShapedExecutable }
        $file = (Resolve-Path -LiteralPath $file).Path
        $start = [Diagnostics.ProcessStartInfo]::new($file)
        $start.WorkingDirectory = Split-Path -Parent $file
        $start.UseShellExecute = $false
        $marker = Join-Path ([IO.Path]::GetTempPath()) ('doroti-frame-' + [guid]::NewGuid() + '.json')
        $start.Environment['DOROTI_WINDOWS_EXPERIMENTAL_ACRYLIC_READY_FILE'] = $marker
        $start.Environment['DOROTI_SAMPLE'] = 'input'
        $timer = [Diagnostics.Stopwatch]::StartNew()
        $process = [Diagnostics.Process]::Start($start)
        try {
            while (!(Test-Path -LiteralPath $marker) -and !$process.HasExited -and $timer.Elapsed.TotalSeconds -lt 30) {
                Start-Sleep -Milliseconds 10
            }
            $first = $timer.Elapsed.TotalMilliseconds
            $ready = Get-Content -Raw -LiteralPath $marker | ConvertFrom-Json
            if ($ready.processId -ne $process.Id) { throw 'Unexpected Testbed process ID.' }
            $root = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$ready.hwnd)
            $value = $null
            do {
                $edit = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $label)
                if ($edit) {
                    $value = $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
                    if ($value -eq '한글 재변환 · مرحبا 123 · 👩‍💻') { break }
                }
                Start-Sleep -Milliseconds 20
            } while ($timer.Elapsed.TotalSeconds -lt 30)
            if ($value -ne '한글 재변환 · مرحبا 123 · 👩‍💻') { throw 'Multilingual field did not appear.' }
            $rows += [pscustomobject]@{ profile=$profile; repeat=$repeat; firstVisiblePresentMs=$first
                multilingualFieldObservedMs=$timer.Elapsed.TotalMilliseconds }
        }
        finally {
            if (!$process.HasExited) {
                [void]$process.CloseMainWindow()
                if (!$process.WaitForExit(2500)) { $process.Kill(); $process.WaitForExit() }
            }
            $process.Dispose()
            if (Test-Path -LiteralPath $marker) { Remove-Item -LiteralPath $marker }
        }
    }
}
$rows | ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath $Output
