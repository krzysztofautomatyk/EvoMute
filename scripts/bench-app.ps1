<#
.SYNOPSIS
  Start time, idle CPU and memory of a published build. Automatic muting is off: neither the microphone nor the output
  is touched. Uses its own data folder and instance name.
.EXAMPLE
  pwsh scripts/bench-app.ps1 -Exe src/EvoMute.App.Wpf/bin/Release/net11.0-windows10.0.17763.0/EvoMute.Wpf.exe
#>
param([Parameter(Mandatory)][string]$Exe, [int]$Starts = 5, [int]$IdleSeconds = 60)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path $Exe).Path
$env:EVOMUTE_INSTANCE = 'EvoMuteBench'
$env:EVOMUTE_DATA_DIR = Join-Path ([IO.Path]::GetTempPath()) "evomute-bench-$PID"
New-Item -ItemType Directory -Force $env:EVOMUTE_DATA_DIR | Out-Null
'{ "settingsVersion": 3, "enabled": false, "startWithWindows": false, "language": "en" }' |
    Set-Content "$env:EVOMUTE_DATA_DIR/settings.json"

# MainWindowHandle stays zero for a window of a tray program, so the visible windows are asked for.
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Windows {
    delegate bool Proc(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] static extern bool EnumWindows(Proc proc, IntPtr state);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr window);
    public static bool Shown(uint processId) {
        var shown = false;
        EnumWindows((window, state) => {
            uint id; GetWindowThreadProcessId(window, out id);
            shown |= id == processId && IsWindowVisible(window) && GetWindowTextLength(window) > 0;
            return !shown;
        }, IntPtr.Zero);
        return shown;
    }
}
'@

function Get-App { @(Get-Process | Where-Object { $_.Path -eq $Exe }) }
function Stop-App {
    Start-Process $Exe '--exit' -Wait
    for ($i = 0; (Get-App) -and $i -lt 100; $i++) { Start-Sleep -Milliseconds 100 }
}

if (Get-App) { throw 'this build is already running' }
try {
    $times = foreach ($n in 1..$Starts) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $process = Start-Process $Exe '--settings' -PassThru
        while (-not [Windows]::Shown($process.Id) -and $clock.ElapsedMilliseconds -lt 30000) { Start-Sleep -Milliseconds 10 }
        if (-not [Windows]::Shown($process.Id)) { throw 'no window appeared' }
        $clock.ElapsedMilliseconds
        Start-Sleep 2
        Stop-App
    }
    $sorted = @($times | Sort-Object)
    "start to window, ms: median $($sorted[[int](($sorted.Count - 1) / 2)]) (all: $($times -join ', '))"

    Start-Process $Exe '--minimized'
    Start-Sleep 30
    $before = (Get-App | ForEach-Object { $_.TotalProcessorTime.TotalMilliseconds } | Measure-Object -Sum).Sum
    Start-Sleep $IdleSeconds
    $app = Get-App
    $cpu = ($app | ForEach-Object { $_.TotalProcessorTime.TotalMilliseconds } | Measure-Object -Sum).Sum - $before
    "idle in the tray, $IdleSeconds s: CPU $([int]$cpu) ms of one core"
    foreach ($p in $app | Sort-Object PrivateMemorySize64 -Descending) {
        "  process: private $([math]::Round($p.PrivateMemorySize64 / 1MB, 1)) MB, working set $([math]::Round($p.WorkingSet64 / 1MB, 1)) MB"
    }
}
finally {
    if (Get-App) { Stop-App }
    Remove-Item $env:EVOMUTE_DATA_DIR -Recurse -Force -ErrorAction SilentlyContinue
}
