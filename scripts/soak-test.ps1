<#
.SYNOPSIS
  Samples CPU, memory, handles and threads of a running EvoMute (and its watchdog) and enforces growth budgets.
.EXAMPLE
  pwsh scripts/soak-test.ps1 -Hours 24
#>
param(
    [double]$Hours = 24,
    [int]$IntervalSeconds = 30,
    [string]$Csv = 'soak.csv',
    [double]$MaxPrivateGrowthMb = 30,
    [int]$MaxHandleGrowth = 150,
    [double]$MaxCpuPercentOneCore = 2.0
)
$ErrorActionPreference = 'Stop'
$all = @(Get-CimInstance Win32_Process -Filter "Name='EvoMute.Wpf.exe'")
$main = $all | Where-Object CommandLine -notmatch '--watchdog' | Select-Object -First 1
if (!$main) { throw 'EvoMute is not running.' }
$wd = $all | Where-Object CommandLine -match "--watchdog $($main.ProcessId)" | Select-Object -First 1
$process = Get-Process -Id $main.ProcessId
$wdProcess = if ($wd) { Get-Process -Id $wd.ProcessId -ErrorAction SilentlyContinue } else { $null }
$start = Get-Date
$startCpu = $process.TotalProcessorTime.TotalSeconds
$rows = [Collections.Generic.List[object]]::new()
'time,private_mb,working_set_mb,handles,threads,cpu_seconds,watchdog_private_mb' | Set-Content $Csv
while (((Get-Date) - $start).TotalHours -lt $Hours) {
    Start-Sleep $IntervalSeconds
    $process.Refresh()
    if ($process.HasExited) { throw "EvoMute ended after $((Get-Date) - $start)" }
    $wdPrivate = 0.0
    if ($wdProcess) {
        $wdProcess.Refresh()
        if (-not $wdProcess.HasExited) { $wdPrivate = $wdProcess.PrivateMemorySize64 / 1MB }
    }
    $row = [pscustomobject]@{
        Private = $process.PrivateMemorySize64 / 1MB; Working = $process.WorkingSet64 / 1MB
        Handles = $process.HandleCount; Threads = $process.Threads.Count; Cpu = $process.TotalProcessorTime.TotalSeconds
        WdPrivate = $wdPrivate
    }
    $rows.Add($row)
    [string]::Format([cultureinfo]::InvariantCulture, '{0:s},{1:F1},{2:F1},{3},{4},{5:F2},{6:F1}',
        (Get-Date), $row.Private, $row.Working, $row.Handles, $row.Threads, $row.Cpu, $row.WdPrivate) | Add-Content $Csv
}
if ($rows.Count -eq 0) { throw 'No samples collected.' }
$elapsed = ((Get-Date) - $start).TotalSeconds
$quarter = [Math]::Max(1, [int]($rows.Count / 4))
$first = ($rows | Select-Object -First $quarter | Measure-Object Private -Average).Average
$last = ($rows | Select-Object -Last $quarter | Measure-Object Private -Average).Average
$cpuOneCore = ($process.TotalProcessorTime.TotalSeconds - $startCpu) / $elapsed * 100
$growth = $last - $first
$handleGrowth = $rows[-1].Handles - $rows[0].Handles
"duration       {0:N1} min, {1} samples" -f ($elapsed / 60), $rows.Count
"CPU            {0:N3}% of one core" -f $cpuOneCore
"working set    max {0:N1} MB" -f ($rows | Measure-Object Working -Maximum).Maximum
"private        first quarter {0:N1} MB, last quarter {1:N1} MB (growth {2:+0.0;-0.0;0.0} MB)" -f $first, $last, $growth
"handles        first {0}, last {1} (growth {2:+0;-0;0})" -f $rows[0].Handles, $rows[-1].Handles, $handleGrowth
if ($wdProcess) {
    "watchdog max   {0:N1} MB" -f ($rows | Measure-Object WdPrivate -Maximum).Maximum
}
$failed = 0
if ($growth -gt $MaxPrivateGrowthMb) { Write-Error "Private memory growth ${growth} MB exceeded ${MaxPrivateGrowthMb} MB"; $failed = 1 }
if ($handleGrowth -gt $MaxHandleGrowth) { Write-Error "Handle growth $handleGrowth exceeded $MaxHandleGrowth"; $failed = 1 }
if ($cpuOneCore -gt $MaxCpuPercentOneCore) { Write-Error "CPU ${cpuOneCore}% exceeded ${MaxCpuPercentOneCore}% of one core"; $failed = 1 }
exit $failed
