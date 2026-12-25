<#
.SYNOPSIS
  Starts the packaged program from a portable zip, checks that it stays up without errors (both tray-only and
  with the WPF window open) and that the watchdog starts, then stops it cleanly.
#>
param([Parameter(Mandatory)][string]$Zip, [int]$Seconds = 8)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$work = Join-Path ([IO.Path]::GetTempPath()) "evomute-smoke-$([Guid]::NewGuid().ToString('n'))"
$data = Join-Path $work 'data'
New-Item -ItemType Directory -Force $data | Out-Null
'{ "enabled": false, "updateMode": "Disabled" }' | Set-Content (Join-Path $data 'settings.json')
Expand-Archive -LiteralPath $Zip -DestinationPath (Join-Path $work 'app')
$exe = (Get-ChildItem (Join-Path $work 'app') -Recurse -Filter EvoMute.Wpf.exe | Select-Object -First 1).FullName
if (-not $exe) { throw "no EvoMute.Wpf.exe in $Zip" }

$env:EVOMUTE_DATA_DIR = $data
$env:EVOMUTE_INSTANCE = 'EvoMuteSmoke'
try {
    foreach ($mode in @('--minimized', '--settings')) {
        $program = Start-Process $exe $mode -PassThru
        try {
            Start-Sleep -Seconds $Seconds
            if ($program.HasExited) { throw "the program ($mode) ended by itself with code $($program.ExitCode)" }
            $watchdogs = @(Get-CimInstance Win32_Process -Filter "Name='EvoMute.Wpf.exe'" |
                Where-Object { $_.ExecutablePath -eq $exe -and $_.CommandLine -match '--watchdog' })
            if (-not $watchdogs) { throw "watchdog did not start alongside ($mode)" }
            Start-Process $exe '--exit' -Wait
            if (-not $program.WaitForExit(30000)) { throw "the program ($mode) did not exit when told to" }
        }
        finally {
            if ($program -and -not $program.HasExited) { Stop-Process -Id $program.Id -Force }
        }
    }
}
finally {
    Remove-Item Env:EVOMUTE_DATA_DIR, Env:EVOMUTE_INSTANCE -ErrorAction SilentlyContinue
}

$log = Get-Content (Join-Path $data 'logs/evomute.log')
$bad = @($log | Select-String -Pattern '\[(Error|Critical)\]')
if ($bad) { throw "errors in the log:`n$($bad -join "`n")" }
foreach ($expected in 'Starting:', 'Stopped') {
    if (-not ($log | Select-String -SimpleMatch "EvoMute: $expected")) { throw "the log has no '$expected' line" }
}
# The watchdog leaves a moment after the program.
for ($i = 0; $i -lt 20; $i++) {
    $left = @(Get-Process EvoMute.Wpf -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
    if (-not $left) { break }
    Start-Sleep -Milliseconds 500
}
if ($left) { $left | Stop-Process -Force; throw 'a process of the test copy stayed behind' }
Remove-Item $work -Recurse -Force
"Smoke test passed (tray + WPF window + watchdog): $(Split-Path $Zip -Leaf)"
