<#
.SYNOPSIS
Presses real global shortcuts for a test copy that has no window and checks what they do. Mutes the default output briefly.
.EXAMPLE
pwsh scripts/shortcut-test.ps1 -Exe src/EvoMute.App.Wpf/bin/Release/net11.0-windows10.0.17763.0/EvoMute.Wpf.exe
#>
param([Parameter(Mandatory)] [string]$Exe)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -Name Keys -Namespace ShortcutTest -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, System.UIntPtr extra);'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$Exe = (Resolve-Path $Exe).Path
$bench = Join-Path (Split-Path $PSScriptRoot) 'tools/EvoMute.Bench/bin/Release/net11.0-windows10.0.17763.0/EvoMute.Bench.exe'
$data = Join-Path ([IO.Path]::GetTempPath()) ("evomute-keys-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $data | Out-Null
$env:EVOMUTE_DATA_DIR = $data
$env:EVOMUTE_INSTANCE = 'EvoMuteKeyTest'
$failed = 0
function Assert-That([string]$Name, [bool]$Condition) { "$(if ($Condition) { 'PASS' } else { 'FAIL'; $script:failed++ }) $Name" }
function Get-Muted { [bool](& $bench devices | Where-Object { $_ -match '^OUT .*IsDefault = True.*muted=True' }) }
function Get-Setting([string]$Name) { (Get-Content (Join-Path $data 'settings.json') -Raw | ConvertFrom-Json).$Name }
# Ctrl+Alt+Shift with a function key: used by hardly anything.
function Send-Shortcut([byte]$Key) {
    $all = 0x11, 0x12, 0x10, $Key
    foreach ($k in $all) { [ShortcutTest.Keys]::keybd_event($k, 0, 0, [UIntPtr]::Zero) }
    [array]::Reverse($all)
    foreach ($k in $all) { [ShortcutTest.Keys]::keybd_event($k, 0, 2, [UIntPtr]::Zero) }
    Start-Sleep 2
}
@{ settingsVersion = 3; startWithWindows = $false; language = 'en'; trigger = 'HeadsetCallMode'; updateMode = 'Manual'; showNotifications = $false
    globalHotkey = 'Ctrl+Alt+Shift+F6'
    shortcuts = @{ emergencyRestore = 'Ctrl+Alt+Shift+F7'; nextProfile = 'Ctrl+Alt+Shift+F8'; previousProfile = 'Ctrl+Alt+Shift+F9'; open = 'Ctrl+Alt+Shift+F11' } } |
    ConvertTo-Json | Set-Content (Join-Path $data 'settings.json') -Encoding utf8NoBOM
if (Get-Muted) { throw 'The default output is already muted; the test would prove nothing.' }
try {
    $process = Start-Process $Exe '--minimized' -PassThru
    Start-Sleep 5
    Send-Shortcut 0x75
    if (-not (Get-Content (Join-Path $data 'settings.json') -Raw).Contains('"enabled"')) {
        throw 'BLOCKED: the keys had no effect. Some remote or restricted sessions let no simulated keys through; run it at the computer itself.'
    }
    Assert-That 'on/off turns it off' (-not (Get-Setting enabled))
    Send-Shortcut 0x75; Assert-That 'on/off turns it on again' (Get-Setting enabled)
    Send-Shortcut 0x77; Assert-That 'next profile' ((Get-Setting activeProfile) -eq 'Gaming')
    Send-Shortcut 0x78; Assert-That 'previous profile' ((Get-Setting activeProfile) -eq 'Default')
    Send-Shortcut 0x7A
    $mine = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $window = $null
    for ($i = 0; $i -lt 20 -and -not $window; $i++) {
        $window = [System.Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $mine) | Where-Object { $_.Current.Name -eq 'EvoMute' } | Select-Object -First 1
        Start-Sleep -Milliseconds 500
    }
    Assert-That 'open shows the window' ($null -ne $window)
    $named = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, 'Mute now')
    $window.FindFirst('Descendants', $named).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep 1
    Assert-That 'muted before the emergency restore' (Get-Muted)
    $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    Start-Sleep 1
    Send-Shortcut 0x76; Assert-That 'emergency restore works without a window' (-not (Get-Muted))
}
finally {
    Start-Process $Exe '--exit' -Wait
    Start-Process $Exe '--restore' -Wait
    Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item Env:EVOMUTE_DATA_DIR, Env:EVOMUTE_INSTANCE
}
"Muted at the end: $(Get-Muted)"
"$failed failed"
exit $failed
