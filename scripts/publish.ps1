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

$version = (dotnet msbuild src/EvoMute.App.Wpf -getProperty:Version).Trim()
$channels = @(if ($version.Contains('-')) { 'beta' } else { 'stable', 'beta' })
$release = Join-Path $root 'artifacts/release'
$packed = Join-Path $root 'artifacts/packed'
foreach ($folder in $release, $packed) { if (Test-Path $folder) { Remove-Item $folder -Recurse -Force } }
New-Item -ItemType Directory -Force $release | Out-Null

& "$PSScriptRoot/compliance.ps1" -OutputDirectory $release
Move-Item "$release/EvoMute.sbom.cdx.json" "$release/EvoMute-$version.sbom.cdx.json"

# The section of this version in the changelog, or the one for unreleased changes.
$changelog = Get-Content CHANGELOG.md -Raw
$section = [regex]::Match($changelog, "(?ms)^## [^\r\n]*$([regex]::Escape($version))(?![\w.-]).*?(?=^## |\z)")
if (-not $section.Success) { $section = [regex]::Match($changelog, '(?ms)^## .*?(?=^## |\z)') }
$notes = "$release/RELEASE_NOTES.md"
Set-Content $notes $section.Value.TrimEnd()

foreach ($arch in $Architectures) {
    foreach ($channel in $channels) {
        $out = Join-Path $packed "$arch-$channel"
        & "$PSScriptRoot/pack-velopack.ps1" -Version $version -Channel $channel -Arch $arch -Output $out `
            -UpdateRepository $UpdateRepository -ReleaseNotes $notes `
            -Include LICENSE, PRIVACY.md, "$release/THIRD-PARTY-NOTICES.txt"
        Copy-Item "$out/*-full.nupkg", "$out/releases.win-$arch-$channel.json" $release
    }

    # One installer and one zip for each processor; neither is part of the update feed, so they can have plain names.
    $first = Join-Path $packed "$arch-$($channels[0])"
    Copy-Item (Get-Item "$first/*-Setup.exe").FullName "$release/EvoMute-$version-Setup-win-$arch.exe"
    Copy-Item (Get-Item "$first/*-Portable.zip").FullName "$release/EvoMute-$version-Portable-win-$arch.zip"
}

Get-ChildItem $release -File | Sort-Object Name | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)"
} | Set-Content "$release/SHA256SUMS.txt"
& "$PSScriptRoot/verify-release.ps1" -Directory $release
Get-ChildItem $release | Format-Table Name, Length
