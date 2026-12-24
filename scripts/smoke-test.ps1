<#
.SYNOPSIS
  Starts the packaged program from a portable zip, checks that it stays up without errors, and stops it.
.DESCRIPTION
  A test copy with its own data folder and instance name, switched off in its settings, so it neither listens nor mutes.
  The speech model and the audio libraries are loaded all the same, which is what a broken package fails on.
.EXAMPLE
  pwsh scripts/smoke-test.ps1 -Zip artifacts/release/EvoMute-2.4.2-Portable-win-x64.zip
#>
param([Parameter(Mandatory)][string]$Zip, [int]$Seconds = 10)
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
$program = $null
try {
    $program = Start-Process $exe '--minimized' -PassThru
    Start-Sleep -Seconds $Seconds
    if ($program.HasExited) { throw "the program ended by itself with code $($program.ExitCode)" }
    Start-Process $exe '--exit' -Wait
    if (-not $program.WaitForExit(30000)) { throw 'the program did not exit when told to' }
}
finally {
    if ($program -and -not $program.HasExited) { Stop-Process -Id $program.Id -Force }
    Remove-Item Env:EVOMUTE_DATA_DIR, Env:EVOMUTE_INSTANCE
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
"Smoke test passed: $(Split-Path $Zip -Leaf)"
