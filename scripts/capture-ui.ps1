<#
.SYNOPSIS
Starts a test copy of EvoMute, opens every section through UI Automation and saves what the window really shows.
.EXAMPLE
pwsh scripts/capture-ui.ps1 -Exe path\EvoMute.Wpf.exe -Out .work\shots -Theme Dark -Language pl
#>
param(
    [Parameter(Mandatory)] [string]$Exe,
    [Parameter(Mandatory)] [string]$Out,
    [ValidateSet('Dark', 'Light', 'System')] [string]$Theme = 'Dark',
    [string]$Language = 'pl',
    [hashtable]$Settings = @{},
    [int]$Width = 0,
    [int]$Height = 0
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing.Common
Add-Type -Name Native -Namespace Capture -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool PrintWindow(System.IntPtr h, System.IntPtr dc, uint flags);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool GetWindowRect(System.IntPtr h, out RECT r);
[System.Runtime.InteropServices.DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(System.IntPtr h, int a, out RECT r, int size);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetWindowPos(System.IntPtr h, System.IntPtr after, int x, int y, int w, int ht, uint f);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(System.IntPtr c);
[System.Runtime.InteropServices.DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint state);
public struct RECT { public int L, T, R, B; }
'@
[void][Capture.Native]::SetProcessDpiAwarenessContext([IntPtr]-4)
[void][Capture.Native]::SetThreadExecutionState([uint32]2147483651) # WPF draws nothing while the display sleeps

New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$data = Join-Path ([IO.Path]::GetTempPath()) ("evomute-capture-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $data | Out-Null
# The headset trigger never opens the microphone, so a capture mutes nothing.
$values = @{ settingsVersion = 3; startWithWindows = $false; startMinimized = $true; language = $Language; theme = $Theme
    trigger = 'HeadsetCallMode'; globalHotkey = ''; shortcuts = @{ emergencyRestore = '' }; updateMode = 'Manual'; showNotifications = $false }
foreach ($key in $Settings.Keys) { $values[$key] = $Settings[$key] }
$values | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $data 'settings.json') -Encoding utf8NoBOM

$env:EVOMUTE_DATA_DIR = $data
$env:EVOMUTE_INSTANCE = 'EvoMuteCapture'
$process = Start-Process $Exe '--settings' -PassThru
try {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $mine = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $window = $null
    for ($i = 0; $i -lt 60 -and -not $window; $i++) {
        Start-Sleep -Milliseconds 500
        $window = $root.FindAll('Children', $mine) | Where-Object { $_.Current.Name -eq 'EvoMute' } | Select-Object -First 1
    }
    if (-not $window) { throw 'The window did not open' }
    $handle = [IntPtr]$window.Current.NativeWindowHandle
    Start-Sleep 2
    if ($Width -and $Height) { [void][Capture.Native]::SetWindowPos($handle, 0, 20, 20, $Width, $Height, 0x14); Start-Sleep 1 }

    function Save([string]$Name) {
        Start-Sleep -Milliseconds 700
        $full = [Capture.Native+RECT]::new(); $seen = [Capture.Native+RECT]::new()
        [void][Capture.Native]::GetWindowRect($handle, [ref]$full)
        [void][Capture.Native]::DwmGetWindowAttribute($handle, 9, [ref]$seen, 16)
        $bitmap = [System.Drawing.Bitmap]::new($full.R - $full.L, $full.B - $full.T)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $dc = $graphics.GetHdc(); [void][Capture.Native]::PrintWindow($handle, $dc, 2); $graphics.ReleaseHdc($dc); $graphics.Dispose()
        $area = [System.Drawing.Rectangle]::new($seen.L - $full.L, $seen.T - $full.T, $seen.R - $seen.L, $seen.B - $seen.T)
        $cut = $bitmap.Clone($area, $bitmap.PixelFormat)
        # An empty picture means that Windows did not draw, for example because the display sleeps.
        $first = $cut.GetPixel(300, 300).ToArgb()
        if (-not (0..40 | Where-Object { $cut.GetPixel(18 + $_, 40).ToArgb() -ne $first })) { throw "$Name is empty: is the display on?" }
        $cut.Save((Join-Path $Out "$Name.png")); $cut.Dispose(); $bitmap.Dispose()
        "$Name $($area.Width)x$($area.Height)"
    }
    function Find([string]$Type) {
        $kind = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::$Type)
        $window.FindAll('Descendants', $kind)
    }

    $tabs = @(Find 'TabItem')
    for ($i = 0; $i -lt $tabs.Count; $i++) {
        $tabs[$i].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Save ('{0:00}-{1}' -f ($i + 1), ($tabs[$i].Current.Name -replace '[^\p{L}\d]+', '-'))
    }

    # Pages inside Settings: their tiles have identifiers that start with "Page.".
    $tiles = @(Find 'Button' | Where-Object { $_.Current.AutomationId -like 'Page.*' } | ForEach-Object { $_.Current.AutomationId })
    foreach ($id in $tiles) {
        $tabs[-1].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $back = Find 'Button' | Where-Object { $_.Current.AutomationId -eq 'Back' -and -not $_.Current.IsOffscreen } | Select-Object -First 1
        if ($back) { $back.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 400 }
        $tile = Find 'Button' | Where-Object { $_.Current.AutomationId -eq $id } | Select-Object -First 1
        $tile.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        Save ('settings-' + $id.Substring(5))
    }
}
finally {
    Start-Process $Exe '--exit' -Wait
    if (-not $process.WaitForExit(10000)) { Write-Warning 'The test copy did not end by itself' }
    Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item Env:EVOMUTE_DATA_DIR, Env:EVOMUTE_INSTANCE
}
