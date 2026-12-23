<#
.SYNOPSIS
  Lets you try an update by hand, without GitHub: installs an older test version of EvoMute and offers it the current one
  from a local folder. The test copy is "EvoMuteTest" with data of its own; a real installation is not touched.
.EXAMPLE
  pwsh scripts/try-update.ps1          # build both, install the old one, start it
  pwsh scripts/try-update.ps1 -Start   # start it again
  pwsh scripts/try-update.ps1 -Remove  # uninstall it and delete its data
#>
param([string]$From = '2.0.0', [switch]$Start, [switch]$Remove)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# The progress display of MSBuild crashes in some embedded terminals (it cannot set the console encoding).
$env:MSBUILDTERMINALLOGGER = 'off'
$root = Split-Path $PSScriptRoot
$id = 'EvoMuteTest'
$install = Join-Path $env:LOCALAPPDATA $id
$data = Join-Path $env:LOCALAPPDATA "$id.Data"
$feed = Join-Path $root 'artifacts/try-update'
$exe = Join-Path $install 'current/EvoMute.Wpf.exe'

if ($Remove) {
    if (Test-Path "$install/Update.exe") { Start-Process "$install/Update.exe" 'uninstall', '--silent' -Wait }
    Remove-Item $data, $feed -Recurse -Force -ErrorAction SilentlyContinue
    "Removed."
    return
}

# Read by the test copy only; a real installation ignores it.
$env:EVOMUTE_UPDATE_FEED = $feed

if (-not $Start) {
    if (Test-Path $install) { throw "The test copy is already installed; use -Start, or -Remove first." }
    if (Test-Path $feed) { Remove-Item $feed -Recurse -Force }
    $to = (dotnet msbuild (Join-Path $root 'src/EvoMute.App.Wpf') -getProperty:Version).Trim()

    & "$PSScriptRoot/pack-velopack.ps1" -Version $From -PackId $id -Output $feed
    New-Item -ItemType Directory -Force $data | Out-Null
    # Muting starts turned off, so that trying an update does not mute anything.
    '{ "settingsVersion": 3, "enabled": false, "startWithWindows": false }' | Set-Content "$data/settings.json"
    Start-Process (Get-Item "$feed/$id-$From-*-Setup.exe").FullName '--silent' -Wait
    & "$PSScriptRoot/pack-velopack.ps1" -Version $to -PackId $id -Output $feed
    "Installed $From; $to waits in $feed."
}

Start-Process $exe '--settings'
"In the window: Updates > Check for updates > Download > Install and restart."
