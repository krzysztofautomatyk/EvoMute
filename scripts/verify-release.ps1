# Fails unless every package the feeds announce is there with the announced hash, and the listed checksums match.
#   pwsh scripts/verify-release.ps1 -Directory artifacts/release
param([Parameter(Mandatory)][string]$Directory)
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
$sums = Join-Path $Directory 'SHA256SUMS.txt'
if (Test-Path $sums) {
    foreach ($line in Get-Content $sums) {
        $hash, $name = $line -split '  ', 2
        if ((Get-FileHash (Join-Path $Directory $name) -Algorithm SHA256).Hash -ne $hash) { throw "checksum of $name differs" }
    }
    'ok: SHA256SUMS.txt'
}
