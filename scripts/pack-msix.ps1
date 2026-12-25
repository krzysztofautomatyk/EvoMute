#requires -Version 7.0
<#
.SYNOPSIS
  Builds a Microsoft Store-ready MSIX package of EvoMute with the external self-updater disabled.
.DESCRIPTION
  Publishes EvoMute.App.Wpf self-contained with empty EvoMuteUpdateRepository, generates Store PNG assets if needed,
  stamps AppxManifest.xml (4-part version as required by MSIX), and packs with makeappx.exe from Windows Kits.
  Does NOT submit anything to Partner Center.
.EXAMPLE
  pwsh scripts/pack-msix.ps1 -Arch x64
  pwsh scripts/pack-msix.ps1 -Arch x64 -Publisher "CN=YOUR-PARTNER-CENTER-ID" -IdentityName "YourOrg.EvoMute"
#>
param(
    [string]$Version = '',
    [ValidateSet('x64', 'arm64')][string]$Arch = 'x64',
    [string]$Output = (Join-Path (Split-Path $PSScriptRoot) 'artifacts/msix'),
    [string]$IdentityName = 'krzysztofautomatyk.EvoMute',
    [string]$Publisher = 'CN=krzysztofautomatyk',
    [string]$PublisherDisplayName = 'EvoMute contributors',
    [string]$SignParams = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$env:MSBUILDTERMINALLOGGER = 'off'

$root = Split-Path $PSScriptRoot
if (-not $Version) {
    $Version = (dotnet msbuild (Join-Path $root 'src/EvoMute.App.Wpf') -getProperty:Version).Trim()
}
# MSIX requires a 4-part numeric version (Major.Minor.Build.Revision). Strip prerelease suffixes if present.
$baseVersion = ($Version -split '-', 2)[0]
$parts = $baseVersion.Split('.')
while ($parts.Count -lt 4) { $parts += '0' }
$msixVersion = ($parts[0..3] -join '.')

$makeAppx = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Filter 'makeappx.exe' -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\x64\\makeappx\.exe$' } |
    Sort-Object FullName -Descending |
    Select-Object -First 1 -ExpandProperty FullName
if (-not $makeAppx) { throw 'makeappx.exe not found in Windows Kits 10.' }

$assetsDir = Join-Path $root 'packaging/msix/Assets'
if (-not (Test-Path (Join-Path $assetsDir 'StoreLogo.png'))) {
    & (Join-Path $PSScriptRoot 'make-store-assets.ps1')
}

$staging = Join-Path $root "artifacts/msix-staging/$Arch"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
New-Item -ItemType Directory -Force $staging, $Output | Out-Null

$project = Join-Path $root 'src/EvoMute.App.Wpf'
dotnet restore $project --locked-mode
if ($LASTEXITCODE) { throw 'restore failed' }

# Explicitly clear EvoMuteUpdateRepository so the Store package never checks GitHub Releases.
dotnet publish $project -c Release -r "win-$Arch" --self-contained --no-restore -o $staging `
    "-p:Version=$baseVersion" `
    '-p:ContinuousIntegrationBuild=true' `
    '-p:EvoMuteUpdateRepository=' `
    '-p:EvoMuteUpdatePublicKey='
if ($LASTEXITCODE) { throw 'publish failed' }

Get-ChildItem $staging -Recurse -Include *.pdb, *.lib | Remove-Item
foreach ($doc in 'LICENSE', 'PRIVACY.md', 'RECOVERY_GUIDE.md', 'THIRD_PARTY_NOTICES.txt') {
    $src = Join-Path $root $doc
    if (Test-Path $src) { Copy-Item $src $staging }
}

Copy-Item $assetsDir (Join-Path $staging 'Assets') -Recurse

$utf8NoBom = [Text.UTF8Encoding]::new($false)
$template = [IO.File]::ReadAllText((Join-Path $root 'packaging/msix/AppxManifest.template.xml'), $utf8NoBom)
$manifest = $template `
    -replace '__IDENTITY_NAME__', $IdentityName `
    -replace '__PUBLISHER__', $Publisher `
    -replace '__PUBLISHER_DISPLAY_NAME__', $PublisherDisplayName `
    -replace '__VERSION__', $msixVersion `
    -replace '__ARCH__', $Arch
[IO.File]::WriteAllText((Join-Path $staging 'AppxManifest.xml'), $manifest, $utf8NoBom)

$msixPath = Join-Path $Output "EvoMute-$Version-win-$Arch.msix"
& $makeAppx pack /d $staging /p $msixPath /o
if ($LASTEXITCODE) { throw "makeappx failed (exit $LASTEXITCODE)" }

if (-not $SignParams -and $env:EVOMUTE_SIGN_PARAMS) { $SignParams = $env:EVOMUTE_SIGN_PARAMS }
if ($SignParams) {
    $signTool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Filter 'signtool.exe' -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName
    if (-not $signTool) { throw 'signtool.exe not found in Windows Kits 10.' }
    & $signTool sign $SignParams.Split(' ', [StringSplitOptions]::RemoveEmptyEntries) $msixPath
    if ($LASTEXITCODE) { throw "signtool failed (exit $LASTEXITCODE)" }
}

Get-Item $msixPath | Format-Table Name, Length
"MSIX created: $msixPath (version $msixVersion, updater disabled)"
