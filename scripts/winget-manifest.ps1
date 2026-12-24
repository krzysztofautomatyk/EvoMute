<#
.SYNOPSIS
  Writes the winget manifest of a published release into artifacts/winget. Submits nothing.
.DESCRIPTION
  Takes the installers from a folder holding the release assets (artifacts/release, or `gh release download`) and writes
  the three files of a manifest. Check them with `winget validate`, then send them to microsoft/winget-pkgs yourself.
  The addresses in the manifest work only once the release of that version is published.
.EXAMPLE
  gh release download v2.4.2 --dir artifacts/release --pattern '*Setup*'
  pwsh scripts/winget-manifest.ps1 -Version 2.4.2
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$Directory = (Join-Path (Split-Path $PSScriptRoot) 'artifacts/release'),
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot) 'artifacts/winget'),
    [string]$Repository = 'https://github.com/krzysztofautomatyk/EvoMute'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$id = 'EvoMute.EvoMute'
$installers = foreach ($arch in 'x64', 'arm64') {
    $name = "EvoMute-$Version-Setup-win-$arch.exe"
    $file = Join-Path $Directory $name
    if (Test-Path $file) {
        @"
  - Architecture: $arch
    InstallerUrl: $Repository/releases/download/v$Version/$name
    InstallerSha256: $((Get-FileHash $file -Algorithm SHA256).Hash)
"@
    }
}
if (-not $installers) { throw "No installer of version $Version in $Directory" }

New-Item -ItemType Directory -Force $Output | Out-Null
function Write-Manifest($name, $type, $body) {
    $header = "# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$type.1.10.0.schema.json"
    Set-Content (Join-Path $Output $name) "$header`nPackageIdentifier: $id`nPackageVersion: $Version`n$body`nManifestType: $type`nManifestVersion: 1.10.0"
}

Write-Manifest "$id.yaml" 'version' 'DefaultLocale: en-US'
# The values of the Velopack installer: per user, its id as the key of the uninstall entry.
Write-Manifest "$id.installer.yaml" 'installer' @"
MinimumOSVersion: 10.0.17763.0
InstallerType: exe
Scope: user
InstallModes:
  - silent
InstallerSwitches:
  Silent: --silent
  SilentWithProgress: --silent
UpgradeBehavior: install
ProductCode: EvoMuteApp
AppsAndFeaturesEntries:
  - DisplayName: EvoMute
    Publisher: EvoMute contributors
    ProductCode: EvoMuteApp
Installers:
$($installers -join "`n")
"@
Write-Manifest "$id.locale.en-US.yaml" 'defaultLocale' @"
PackageLocale: en-US
Publisher: EvoMute contributors
PublisherUrl: $Repository
PublisherSupportUrl: $Repository/issues
PrivacyUrl: $Repository/blob/main/PRIVACY.md
PackageName: EvoMute
PackageUrl: $Repository
License: MIT
LicenseUrl: $Repository/blob/main/LICENSE
ShortDescription: Mutes the sound of the computer while you speak.
Description: A tray program that mutes or lowers the audio output while you speak, for dictation with headphones. Speech is detected on the computer; nothing is recorded or sent.
Tags:
  - audio
  - mute
  - dictation
  - microphone
"@
"Manifest written to $Output"
