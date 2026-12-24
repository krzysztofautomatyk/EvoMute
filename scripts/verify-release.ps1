# Fails unless every package the feeds announce is there with the announced hash, and the listed checksums match.
#   pwsh scripts/verify-release.ps1 -Directory artifacts/release
# With -RequireSignature also unless every package is signed with the key of Directory.Build.props, if there is one.
param([Parameter(Mandatory)][string]$Directory, [switch]$RequireSignature)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$feeds = @(Get-ChildItem $Directory -Filter 'releases.*.json')
if (-not $feeds) { throw 'no release feed' }
foreach ($feed in $feeds) {
    foreach ($asset in (Get-Content $feed.FullName -Raw | ConvertFrom-Json).Assets) {
        $file = Join-Path $Directory $asset.FileName
        if (-not (Test-Path $file)) { throw "$($feed.Name) announces a missing file: $($asset.FileName)" }
        if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $asset.SHA256) { throw "hash of $($asset.FileName) differs from $($feed.Name)" }
        "ok: $($feed.Name) -> $($asset.FileName)"
    }
}
if ($RequireSignature) {
    $root = Split-Path $PSScriptRoot
    $publicKey = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).SelectSingleNode('//EvoMuteUpdatePublicKey').InnerText.Trim()
    if ($publicKey) {
        dotnet run --project (Join-Path $root 'tools/EvoMute.Sign') -c Release -- verify (Resolve-Path $Directory).Path $publicKey
        if ($LASTEXITCODE) { throw 'a release without a valid signature cannot be installed by the program' }
    }
    else { 'no public key in Directory.Build.props: releases are not signed' }
}
$sums = Join-Path $Directory 'SHA256SUMS.txt'
if (Test-Path $sums) {
    foreach ($line in Get-Content $sums) {
        $hash, $name = $line -split '  ', 2
        if ((Get-FileHash (Join-Path $Directory $name) -Algorithm SHA256).Hash -ne $hash) { throw "checksum of $name differs" }
    }
    'ok: SHA256SUMS.txt'
}

$notices = Join-Path $Directory 'THIRD-PARTY-NOTICES.txt'
if (Test-Path $notices) {
    # MIT and the like require the text itself, not only the name of the licence.
    if (Select-String $notices -Pattern '^Licensed under (MIT|Apache-2\.0|BSD-\d-Clause)\.' -Quiet) { throw 'a notice names a licence without its text' }
    'ok: THIRD-PARTY-NOTICES.txt'
}
foreach ($sbom in Get-ChildItem $Directory -Filter '*.sbom.cdx.json') {
    $version = (Get-Content $sbom.FullName -Raw | ConvertFrom-Json).metadata.component.version
    if ($version -eq '0.0.0') { throw "$($sbom.Name) does not say which version it describes" }
    "ok: $($sbom.Name) ($version)"
}
