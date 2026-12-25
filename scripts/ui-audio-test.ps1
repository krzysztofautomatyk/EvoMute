<#
.SYNOPSIS
Presses the real buttons of a test copy and checks the real default output: test, mute and restore, pause, and a process
killed while muted. Mutes the default output for some seconds and restores it.
.EXAMPLE
pwsh scripts/ui-audio-test.ps1 -Exe src/EvoMute.App.Wpf/bin/Release/net11.0-windows10.0.17763.0/EvoMute.Wpf.exe
#>
param([Parameter(Mandatory)] [string]$Exe)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$Exe = (Resolve-Path $Exe).Path
$bench = Join-Path (Split-Path $PSScriptRoot) 'tools/EvoMute.Bench/bin/Release/net11.0-windows10.0.17763.0/EvoMute.Bench.exe'
$data = Join-Path ([IO.Path]::GetTempPath()) ("evomute-ui-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $data | Out-Null
$env:EVOMUTE_DATA_DIR = $data
$env:EVOMUTE_INSTANCE = 'EvoMuteUiTest'
$failed = 0

function Get-Output {
    $line = & $bench devices | Where-Object { $_ -match '^OUT .*IsDefault = True' }
    if ($line -notmatch 'volume=(\S+) muted=(\S+)') { throw 'No default output' }
    [pscustomobject]@{ Volume = $Matches[1]; Muted = $Matches[2] -eq 'True' }
}
function Assert-That([string]$Name, [bool]$Condition) {
    "$(if ($Condition) { 'PASS' } else { 'FAIL'; $script:failed++ }) $Name"
}
function Open-Window {
    $script:process = Start-Process $Exe '--settings' -PassThru
    $mine = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 500
        $script:window = [System.Windows.Automation.AutomationElement]::RootElement.FindAll('Children', $mine) |
            Where-Object { $_.Current.Name -eq 'EvoMute' } | Select-Object -First 1
        if ($window) { Start-Sleep 2; return }
    }
    throw 'The window did not open'
}
function Open-Section([string]$Name) {
    $named = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
    $entry = $window.FindAll('Descendants', $named) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.TabItem' } | Select-Object -First 1
    $entry.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep 1
}
function Push-Button([string]$Name) {
    $named = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Name)
    $button = $window.FindAll('Descendants', $named) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' } | Select-Object -First 1
    if (-not $button) { throw "No button $Name" }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

@{ settingsVersion = 3; startWithWindows = $false; language = 'en'; trigger = 'HeadsetCallMode'; globalHotkey = ''
    shortcuts = @{ emergencyRestore = '' }; updateMode = 'Manual'; showNotifications = $false } |
    ConvertTo-Json | Set-Content (Join-Path $data 'settings.json') -Encoding utf8NoBOM
$before = Get-Output
if ($before.Muted) { throw 'The default output is already muted; the test would prove nothing.' }
try {
    Open-Window
    # On Devices: the large button of the overview offers something else on a computer without a microphone.
    Open-Section 'Devices'
    Push-Button 'Test muting'
    Start-Sleep -Milliseconds 700
    Assert-That 'the test mutes' (Get-Output).Muted
    Start-Sleep 3
    $after = Get-Output
    Assert-That 'the test gives the sound back by itself' (-not $after.Muted -and $after.Volume -eq $before.Volume)

    Open-Section 'Overview'
    Push-Button 'Mute now'
    Start-Sleep 1
    Assert-That '"Mute now" mutes' (Get-Output).Muted
    Push-Button 'Restore audio'
    Start-Sleep 1
    $after = Get-Output
    Assert-That '"Restore audio" gives it back' (-not $after.Muted -and $after.Volume -eq $before.Volume)

    Push-Button 'Mute now'
    Start-Sleep 1
    Push-Button 'Pause'
    Start-Sleep 1
    Assert-That 'pausing while muted gives it back' (-not (Get-Output).Muted)
    Push-Button 'Resume'
    Start-Sleep 1

    Push-Button 'Mute now'
    Start-Sleep 1
    Assert-That 'muted before the end of the process' (Get-Output).Muted
    Stop-Process -Id $process.Id -Force
    Start-Sleep 3
    $after = Get-Output
    Assert-That 'the watchdog gives it back after the process was killed' (-not $after.Muted -and $after.Volume -eq $before.Volume)
    Assert-That 'nothing is left in the journal' (-not (Test-Path (Join-Path $data 'recovery.json')))

    Open-Window
    Push-Button 'Mute now'
    Start-Sleep 1
    Start-Process $Exe '--exit' -Wait
    Assert-That 'leaving while muted gives it back' (-not (Get-Output).Muted)
}
finally {
    Start-Process $Exe '--exit' -Wait
    Start-Process $Exe '--restore' -Wait
    Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item Env:EVOMUTE_DATA_DIR, Env:EVOMUTE_INSTANCE
}
$last = Get-Output
"Output before: $($before.Volume) $($before.Muted), after: $($last.Volume) $($last.Muted)"
"$failed failed"
exit $failed
