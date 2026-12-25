<#
.SYNOPSIS
  Kills a process that holds the default output muted and checks that audio comes back,
  first through the watchdog and then through recovery at the next start.
  Mutes the real default output for a few seconds.
#>
param([Parameter(Mandatory)][string]$App, [switch]$Strict)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$bench = Join-Path $root 'tools/EvoMute.Bench/bin/Release/net11.0-windows10.0.17763.0/EvoMute.Bench.exe'
$env:EVOMUTE_DATA_DIR = Join-Path ([IO.Path]::GetTempPath()) "evomute-crash-$PID"
# Without a name of its own the watchdog would leave the audio to the installed copy, which has another journal.
$env:EVOMUTE_INSTANCE = 'EvoMuteCrash'
$failed = 0

function Get-Output {
    $line = & $bench devices | Where-Object { $_ -match '^OUT .*IsDefault = True' }
    if ($line -notmatch 'volume=(\S+) muted=(\S+)') { throw 'No default output' }
    [pscustomobject]@{ Volume = [double]$Matches[1]; Muted = $Matches[2] -eq 'True' }
}
function Assert-That($name, $condition) {
    "$(if ($condition) { 'PASS' } else { 'FAIL'; $script:failed++ }) $name"
}

try {
    $before = Get-Output
    if ($before.Muted) { throw 'The default output is already muted; the test would prove nothing.' }
    foreach ($mode in 'CompleteSilence', 'AudioDucking', 'ApplicationMuting') {
        foreach ($path in 'watchdog', 'next start') {
            $holder = $null
            $watchdog = $null
            try {
                $holder = Start-Process $bench "hold $mode" -PassThru -WindowStyle Hidden
                if ($path -eq 'watchdog') { $watchdog = Start-Process $App "--watchdog $($holder.Id)" -PassThru }
                Start-Sleep 2
                $during = Get-Output
                $active = switch ($mode) {
                    'CompleteSilence' { $during.Muted }
                    'AudioDucking' { [Math]::Abs($during.Volume - $before.Volume) -gt 0.02 }
                    default { Test-Path "$env:EVOMUTE_DATA_DIR/recovery.json" }
                }
                if ($mode -eq 'ApplicationMuting' -and !$active) {
                    if ($Strict) {
                        Assert-That "$mode by ${path}: no unmuted session available (strict mode)" $false
                    }
                    else {
                        "SKIP $mode by ${path}: the default output has no unmuted application session"
                    }
                    continue
                }
                Assert-That "$mode is in force" $active
                Stop-Process -Id $holder.Id -Force
                $holder = $null
                if ($path -eq 'watchdog') {
                    $exited = $watchdog.WaitForExit(10000)
                    Assert-That "$mode watchdog exited cleanly" ($exited -and $watchdog.ExitCode -eq 0)
                }
                else {
                    Start-Process $App '--restore' -Wait
                }
                $after = Get-Output
                $volOk = [Math]::Abs($after.Volume - $before.Volume) -le 0.02
                Assert-That "$mode killed, restored by $path (volume $($after.Volume), muted $($after.Muted))" `
                    ($volOk -and !$after.Muted -and !(Test-Path "$env:EVOMUTE_DATA_DIR/recovery.json"))
            }
            finally {
                if ($holder -and -not $holder.HasExited) { Stop-Process -Id $holder.Id -Force -ErrorAction SilentlyContinue }
                if ($watchdog -and -not $watchdog.HasExited) { Stop-Process -Id $watchdog.Id -Force -ErrorAction SilentlyContinue }
            }
        }
    }
}
finally {
    Remove-Item $env:EVOMUTE_DATA_DIR -Recurse -Force -ErrorAction SilentlyContinue
}
"$failed failed"
exit $failed
