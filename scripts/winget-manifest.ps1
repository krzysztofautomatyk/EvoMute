<#
.SYNOPSIS
  Writes the winget manifest of a published release into artifacts/winget. Submits nothing.
.EXAMPLE
  gh release download v3.0.0 --dir artifacts/release --pattern '*Setup*'
  pwsh scripts/winget-manifest.ps1 -Version 3.0.0
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$Directory = (Join-Path (Split-Path $PSScriptRoot) 'artifacts/release'),
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot) 'artifacts/winget'),
    [string]$Repository = 'https://github.com/krzysztofautomatyk/EvoMute',
    [switch]$IncludeArm64
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$id = 'EvoMute.EvoMute'
$utf8NoBom = [Text.UTF8Encoding]::new($false)
$arches = if ($IncludeArm64) { @('x64', 'arm64') } else { @('x64') }
$installers = foreach ($arch in $arches) {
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
    $content = "$header`nPackageIdentifier: $id`nPackageVersion: $Version`n$body`nManifestType: $type`nManifestVersion: 1.10.0`n"
    [IO.File]::WriteAllText((Join-Path $Output $name), $content, $utf8NoBom)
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
PrivacyUrl: $Repository/blob/v$Version/PRIVACY.md
PackageName: EvoMute
PackageUrl: $Repository
License: MIT
LicenseUrl: $Repository/blob/v$Version/LICENSE
ReleaseNotesUrl: $Repository/releases/tag/v$Version
ShortDescription: Mutes the sound of the computer while you speak.
Description: A tray program that mutes or lowers the audio output while you speak, for dictation with headphones. Speech is detected on the computer; nothing is recorded or sent.
Tags:
  - audio
  - mute
  - dictation
  - microphone
Documentations:
  - DocumentLabel: User Guide
    DocumentUrl: $Repository/blob/v$Version/docs/USER_GUIDE.md
  - DocumentLabel: Recovery Guide
    DocumentUrl: $Repository/blob/v$Version/RECOVERY_GUIDE.md
"@
Write-Manifest "$id.locale.pl-PL.yaml" 'locale' @"
PackageLocale: pl-PL
Publisher: EvoMute contributors
PublisherUrl: $Repository
PublisherSupportUrl: $Repository/issues
PrivacyUrl: $Repository/blob/v$Version/PRIVACY.md
PackageName: EvoMute
PackageUrl: $Repository
License: MIT
LicenseUrl: $Repository/blob/v$Version/LICENSE
ReleaseNotesUrl: $Repository/releases/tag/v$Version
ShortDescription: Wycisza dźwięk komputera, gdy mówisz.
Description: Program w zasobniku systemowym, który automatycznie wycisza lub ścisza odtwarzanie dźwięku podczas mówienia, np. przy dyktowaniu w słuchawkach. Wykrywanie mowy działa lokalnie na komputerze; nic nie jest nagrywane ani wysyłane.
Tags:
  - audio
  - wyciszanie
  - dyktowanie
  - mikrofon
Documentations:
  - DocumentLabel: Dokumentacja
    DocumentUrl: $Repository/blob/v$Version/docs/USER_GUIDE.pl.md
  - DocumentLabel: Odzyskiwanie dźwięku
    DocumentUrl: $Repository/blob/v$Version/RECOVERY_GUIDE.md
"@
"Manifest written to $Output"
