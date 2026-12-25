#requires -Version 7.0
<#
.SYNOPSIS
  Builds the release of EvoMute into artifacts/release: for each processor the installer, the portable zip, the update
  package and feed, then the licence notices, SBOM, release notes and SHA256SUMS.txt. Publishes nothing.
.DESCRIPTION
  The version comes from Directory.Build.props. A prerelease goes to the beta channel; a stable version goes to the
  stable and the beta channel, so that beta users get it too.
#>
param(
    [ValidateSet('x64', 'arm64')][string[]]$Architectures = @('x64', 'arm64'),
    # The GitHub repository that publishes releases. Empty keeps the value of Directory.Build.props.
    [string]$UpdateRepository = ''
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
Set-Location $root

$utf8NoBom = [Text.UTF8Encoding]::new($false)
$version = (dotnet msbuild src/EvoMute.App.Wpf -getProperty:Version).Trim()
$channels = @(if ($version.Contains('-')) { 'beta' } else { 'stable', 'beta' })
$release = Join-Path $root 'artifacts/release'
$packed = Join-Path $root 'artifacts/packed'
foreach ($folder in $release, $packed) { if (Test-Path $folder) { Remove-Item $folder -Recurse -Force } }
New-Item -ItemType Directory -Force $release | Out-Null

& "$PSScriptRoot/compliance.ps1" -OutputDirectory $release
Move-Item "$release/EvoMute.sbom.cdx.json" "$release/EvoMute-$version.sbom.cdx.json"

# The section of this version in the changelog is required (never fall back silently to another version).
$changelog = [IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'), $utf8NoBom)
$section = [regex]::Match($changelog, "(?ms)^## [^\r\n]*$([regex]::Escape($version))(?![\w.-]).*?(?=^## |\z)")
if (-not $section.Success) { throw "CHANGELOG.md has no section for version $version" }
$notes = "$release/RELEASE_NOTES.md"
[IO.File]::WriteAllText($notes, ($section.Value.TrimEnd() -replace "`r`n", "`n") + "`n", $utf8NoBom)

foreach ($arch in $Architectures) {
    $publishDir = Join-Path $root "artifacts/velopack-publish/EvoMuteApp-$arch"
    $firstChannel = $channels[0]
    $firstOut = Join-Path $packed "$arch-$firstChannel"
    & "$PSScriptRoot/pack-velopack.ps1" -Version $version -Channel $firstChannel -Arch $arch -Output $firstOut `
        -UpdateRepository $UpdateRepository -ReleaseNotes $notes `
        -Include LICENSE, PRIVACY.md, RECOVERY_GUIDE.md, "$release/THIRD-PARTY-NOTICES.txt"
    Copy-Item "$firstOut/*-full.nupkg", "$firstOut/releases.win-$arch-$firstChannel.json" $release

    foreach ($channel in $channels | Select-Object -Skip 1) {
        $out = Join-Path $packed "$arch-$channel"
        & "$PSScriptRoot/pack-velopack.ps1" -Version $version -Channel $channel -Arch $arch -Output $out `
            -UpdateRepository $UpdateRepository -ReleaseNotes $notes -PublishDirectory $publishDir
        Copy-Item "$out/*-full.nupkg", "$out/releases.win-$arch-$channel.json" $release
    }

    # One installer and one zip for each processor; neither is part of the update feed, so they can have plain names.
    Copy-Item (Get-Item "$firstOut/*-Setup.exe").FullName "$release/EvoMute-$version-Setup-win-$arch.exe"
    Copy-Item (Get-Item "$firstOut/*-Portable.zip").FullName "$release/EvoMute-$version-Portable-win-$arch.zip"
}

$sumLines = Get-ChildItem $release -File | Sort-Object Name | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)"
}
[IO.File]::WriteAllText("$release/SHA256SUMS.txt", ($sumLines -join "`n") + "`n", $utf8NoBom)
& "$PSScriptRoot/verify-release.ps1" -Directory $release
Get-ChildItem $release | Format-Table Name, Length
