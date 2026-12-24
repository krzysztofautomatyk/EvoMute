# Builds the WPF application and packs it with Velopack into a local folder. Publishes nothing.
#   pwsh scripts/pack-velopack.ps1 -Version 2.0.0-beta.1 -Channel beta
param(
    [Parameter(Mandatory)][string]$Version,
    [ValidateSet('stable', 'beta')][string]$Channel = 'stable',
    [ValidateSet('x64', 'arm64')][string]$Arch = 'x64',
    # Another id gives a test installation with its own data, independent of a real one.
    [string]$PackId = 'EvoMuteApp',
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot) 'artifacts/velopack'),
    # Empty keeps the value of Directory.Build.props.
    [string]$UpdateRepository = '',
    # Files copied next to the program (licence, notices).
    [string[]]$Include = @(),
    [string]$ReleaseNotes = '',
    [string[]]$Define = @()
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# The progress display of MSBuild crashes in some embedded terminals (it cannot set the console encoding).
$env:MSBUILDTERMINALLOGGER = 'off'

# The installer of Velopack puts the program into %LOCALAPPDATA%\<id> and removes that folder when uninstalled.
if ($PackId -eq 'EvoMute') { throw 'The id must not be EvoMute: that folder holds settings and the recovery journal.' }

$root = Split-Path $PSScriptRoot
$publish = Join-Path $root "artifacts/velopack-publish/$PackId-$Arch"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

$properties = @("-p:Version=$Version")
if ($UpdateRepository) { $properties += "-p:EvoMuteUpdateRepository=$UpdateRepository" }
if ($Define) { $properties += "-p:ExtraDefine=$($Define -join '%3B')" }
dotnet publish (Join-Path $root 'src/EvoMute.App.Wpf') -c Release -r "win-$Arch" --self-contained -o $publish @properties
if ($LASTEXITCODE) { throw 'publish failed' }
Get-ChildItem $publish -Recurse -Include *.pdb, *.lib | Remove-Item # not needed at run time
foreach ($file in $Include) { Copy-Item $file $publish }
$notes = if ($ReleaseNotes) { @('--releaseNotes', $ReleaseNotes) } else { @() }

# Authenticode, when you have a certificate: EVOMUTE_SIGN_PARAMS holds the parameters of signtool.exe, or
# EVOMUTE_AZURE_SIGN_FILE the description of an Azure Trusted Signing account. Without them nothing is signed.
$signing = @()
if ($env:EVOMUTE_SIGN_PARAMS) { $signing = @('--signParams', $env:EVOMUTE_SIGN_PARAMS) }
elseif ($env:EVOMUTE_AZURE_SIGN_FILE) { $signing = @('--azureTrustedSignFile', $env:EVOMUTE_AZURE_SIGN_FILE) }

Push-Location $root
try {
    dotnet tool restore
    dotnet vpk pack --packId $PackId --packVersion $Version --packDir $publish --mainExe EvoMute.Wpf.exe `
        --packTitle ($PackId -eq 'EvoMuteApp' ? 'EvoMute' : $PackId) --packAuthors 'EvoMute contributors' `
        --channel "win-$Arch-$Channel" --runtime "win-$Arch" --outputDir $Output `
        --icon (Join-Path $root 'src/EvoMute.App.Wpf/EvoMute.ico') --shortcuts StartMenuRoot --delta None @notes @signing
    if ($LASTEXITCODE) { throw 'vpk failed' }
    # Every file name carries the version; vpk leaves it out of the installer and the portable zip.
    foreach ($kind in 'Setup.exe', 'Portable.zip') {
        Move-Item "$Output/$PackId-win-$Arch-$Channel-$kind" "$Output/$PackId-$Version-win-$Arch-$Channel-$kind" -Force
    }
}
finally { Pop-Location }
