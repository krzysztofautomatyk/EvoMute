<#
.SYNOPSIS
  Builds release artifacts: self-contained x64 and arm64 builds, installers, portable zips,
  SBOM, third-party notices and SHA256SUMS.txt. Output: artifacts/release.
#>
param([string[]]$Architectures = @('x64', 'arm64'))
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
Set-Location $root

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version
$release = Join-Path $root 'artifacts/release'
if (Test-Path artifacts) { Remove-Item artifacts -Recurse -Force }
New-Item -ItemType Directory -Force $release | Out-Null

$app = 'src/VoiceMute.App/VoiceMute.App.csproj'
& "$PSScriptRoot/compliance.ps1" -OutputDirectory $release

$iscc = & "$PSScriptRoot/find-iscc.ps1"

foreach ($arch in $Architectures) {
    $out = Join-Path $root "artifacts/publish/$arch"
    dotnet publish $app -c Release -r "win-$arch" --self-contained -p:PublishReadyToRun=true -o $out -v q --nologo -nr:false
    Get-ChildItem $out -Recurse -Include *.pdb, *.lib | Remove-Item # not needed at run time
    Copy-Item LICENSE.txt, PRIVACY.md, "$release/THIRD-PARTY-NOTICES.txt" $out
    & $iscc /Q "/DAppVersion=$version" "/DArch=$arch" "/DSourceDir=$out" "/DOutputDir=$release" installer/VoiceMute.iss
    Compress-Archive "$out/*" "$release/VoiceMute-$version-$arch-portable.zip"
}

Get-ChildItem $release -File | Sort-Object Name | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)"
} | Set-Content "$release/SHA256SUMS.txt"
Get-ChildItem $release | Format-Table Name, Length
