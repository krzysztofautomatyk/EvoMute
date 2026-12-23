<#
.SYNOPSIS
  Installs, starts, updates while running, and uninstalls the published x64 build under the name EvoMuteTest.
  An existing EvoMute installation is not touched. This is the classic WinForms application with its Inno installer;
  the release itself is the WPF application, see scripts/publish.ps1.
#>
$ErrorActionPreference = 'Stop'
$name = 'EvoMuteTest'
$root = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) "evomute-install-$PID"
dotnet publish "$root/src/EvoMute.App" -c Release -r win-x64 --self-contained -o "$root/artifacts/publish/x64" -v q --nologo
if ($LASTEXITCODE) { throw 'publish failed' }
& (& "$PSScriptRoot/find-iscc.ps1") /Q "/DName=$name" /DAppVersion=0.0.1 /DArch=x64 "/DSourceDir=$root/artifacts/publish/x64" "/DOutputDir=$work" "$root/installer/EvoMute.iss"
$Setup = "$work/$name-0.0.1-x64-setup.exe"
$target = Join-Path $env:LOCALAPPDATA "Programs\$name"
$exe = Join-Path $target 'EvoMute.exe'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path $target) { throw "$target already exists." }
$realBefore = (Get-ItemProperty $run).PSObject.Properties['EvoMute']?.Value
$env:EVOMUTE_INSTANCE = $name
$env:EVOMUTE_DATA_DIR = "$work/data"
$failed = 0
function Assert-That($name, $condition) { "$(if ($condition) { 'PASS' } else { 'FAIL'; $script:failed++ }) $name" }
function Get-RunValue { (Get-ItemProperty $run).PSObject.Properties[$name]?.Value }
function Install { (Start-Process $Setup '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru).ExitCode }

Assert-That 'installer returns 0 without elevation' ((Install) -eq 0)
Assert-That 'program files exist' (Test-Path $exe)
Assert-That 'start menu entry exists' (Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\$name.lnk")
Start-Process $exe '--minimized'; Start-Sleep 4
$first = @(Get-Process EvoMute -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
Assert-That 'application and watchdog run' ($first.Count -eq 2)
Assert-That "autostart is registered: $(Get-RunValue)" ((Get-RunValue) -eq "`"$exe`" --minimized")
$first | ForEach-Object { '     private {0:N1} MB, working set {1:N1} MB' -f ($_.PrivateMemorySize64 / 1MB), ($_.WorkingSet64 / 1MB) }

Assert-That 'update over the running application returns 0' ((Install) -eq 0)
Assert-That 'update stopped the old processes' (@(Get-Process EvoMute -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | Where-Object Id -in $first.Id).Count -eq 0)

# The same command line Windows uses at sign-in. Started detached, so that it does not inherit this script's output pipe.
Start-Process cmd "/c start `"`" $(Get-RunValue)" -WindowStyle Hidden; Start-Sleep 4
Assert-That 'autostart command starts the application' (@(Get-Process EvoMute -ErrorAction SilentlyContinue | Where-Object Path -eq $exe).Count -eq 2)

Start-Process "$target\unins000.exe" '/VERYSILENT', '/SUPPRESSMSGBOXES' -Wait; Start-Sleep 3
Assert-That 'uninstall while running removes the processes' (@(Get-Process EvoMute -ErrorAction SilentlyContinue | Where-Object Path -eq $exe).Count -eq 0)
Assert-That 'program files are gone' (!(Test-Path $exe))
Assert-That 'autostart is gone' ($null -eq (Get-RunValue))
Get-Content "$env:EVOMUTE_DATA_DIR/logs/evomute.log" | Select-String 'Error|Warning|Critical'
Assert-That 'the real installation is untouched' ($realBefore -eq (Get-ItemProperty $run).PSObject.Properties['EvoMute']?.Value)
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
"$failed failed"
exit $failed
