<#
.SYNOPSIS
  Samples CPU and memory of a running VoiceMute and reports averages and growth.
.EXAMPLE
  pwsh scripts/soak-test.ps1 -Hours 24
#>
param([double]$Hours = 24, [int]$IntervalSeconds = 30, [string]$Csv = 'soak.csv')
$ErrorActionPreference = 'Stop'
# The main process is the one with a parent other than VoiceMute itself.
$all = Get-CimInstance Win32_Process -Filter "Name='VoiceMute.exe'"
$main = $all | Where-Object CommandLine -notmatch '--watchdog' | Select-Object -First 1
if (!$main) { throw 'VoiceMute is not running.' }
$process = Get-Process -Id $main.ProcessId
$start = Get-Date
$startCpu = $process.TotalProcessorTime.TotalSeconds
$rows = [Collections.Generic.List[object]]::new()
'time,private_mb,working_set_mb,handles,threads,cpu_seconds' | Set-Content $Csv
while (((Get-Date) - $start).TotalHours -lt $Hours) {
    Start-Sleep $IntervalSeconds
    $process.Refresh()
    if ($process.HasExited) { throw "VoiceMute ended after $((Get-Date) - $start)" }
    $row = [pscustomobject]@{
        Private = $process.PrivateMemorySize64 / 1MB; Working = $process.WorkingSet64 / 1MB
        Handles = $process.HandleCount; Threads = $process.Threads.Count; Cpu = $process.TotalProcessorTime.TotalSeconds
    }
    $rows.Add($row)
    [string]::Format([cultureinfo]::InvariantCulture, '{0:s},{1:F1},{2:F1},{3},{4},{5:F2}',
        (Get-Date), $row.Private, $row.Working, $row.Handles, $row.Threads, $row.Cpu) | Add-Content $Csv
}
$elapsed = ((Get-Date) - $start).TotalSeconds
$quarter = [Math]::Max(1, [int]($rows.Count / 4))
$first = ($rows | Select-Object -First $quarter | Measure-Object Private -Average).Average
$last = ($rows | Select-Object -Last $quarter | Measure-Object Private -Average).Average
"duration       {0:N1} min, {1} samples" -f ($elapsed / 60), $rows.Count
"CPU            {0:N3}% of the whole machine ({1} logical processors)" -f (($process.TotalProcessorTime.TotalSeconds - $startCpu) / $elapsed / [Environment]::ProcessorCount * 100), [Environment]::ProcessorCount
"working set    max {0:N1} MB" -f ($rows | Measure-Object Working -Maximum).Maximum
"private        first quarter {0:N1} MB, last quarter {1:N1} MB" -f $first, $last
"handles        first {0}, last {1}" -f $rows[0].Handles, $rows[-1].Handles
