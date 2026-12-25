<#
.SYNOPSIS
  Kills a process that holds the default output muted and checks that audio comes back,
  first through the watchdog and then through recovery at the next start.
  Mutes the real default output for a few seconds.
#>
param([Parameter(Mandatory)][string]$App)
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
    [pscustomobject]@{ Volume = $Matches[1]; Muted = $Matches[2] -eq 'True' }
}
function Assert-That($name, $condition) {
    "$(if ($condition) { 'PASS' } else { 'FAIL'; $script:failed++ }) $name"
}

$before = Get-Output
if ($before.Muted) { throw 'The default output is already muted; the test would prove nothing.' }
foreach ($mode in 'CompleteSilence', 'AudioDucking', 'ApplicationMuting') {
    foreach ($path in 'watchdog', 'next start') {
        $holder = Start-Process $bench "hold $mode" -PassThru -WindowStyle Hidden
        if ($path -eq 'watchdog') { $watchdog = Start-Process $App "--watchdog $($holder.Id)" -PassThru }
        Start-Sleep 2
        $during = Get-Output
        $active = switch ($mode) {
            'CompleteSilence' { $during.Muted }
            'AudioDucking' { $during.Volume -ne $before.Volume }
            default { Test-Path "$env:EVOMUTE_DATA_DIR/recovery.json" }
        }
        if ($mode -eq 'ApplicationMuting' -and !$active) {
            # Nothing to mute, e.g. no application has opened the output. That proves nothing either way.
            Stop-Process -Id $holder.Id -Force
            "SKIP $mode by ${path}: the default output has no unmuted application session"
            continue
        }
        Assert-That "$mode is in force" $active
        Stop-Process -Id $holder.Id -Force
        if ($path -eq 'watchdog') { $watchdog.WaitForExit(5000) | Out-Null } else { Start-Process $App '--restore' -Wait }
        $after = Get-Output
        Assert-That "$mode killed, restored by $path (volume $($after.Volume), muted $($after.Muted))" `
            ($after.Volume -eq $before.Volume -and !$after.Muted -and !(Test-Path "$env:EVOMUTE_DATA_DIR/recovery.json"))
    }
}
Remove-Item $env:EVOMUTE_DATA_DIR -Recurse -Force -ErrorAction SilentlyContinue
"$failed failed"
exit $failed
