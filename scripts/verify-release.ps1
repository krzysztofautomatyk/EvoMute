# Fails unless every package the feeds announce is there with the announced hash, and the listed checksums match.
#   pwsh scripts/verify-release.ps1 -Directory artifacts/release
# With -RequireSignature also unless every package is signed with the key of Directory.Build.props.
param(
    [Parameter(Mandatory)][string]$Directory,
    [switch]$RequireSignature,
    [switch]$AllowUnsigned
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$rootFull = [IO.Path]::GetFullPath($Directory).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
function Assert-SafeChild([string]$name, [string]$source) {
    if ([string]::IsNullOrWhiteSpace($name) -or $name -ne [IO.Path]::GetFileName($name) -or $name.Contains('..') -or $name -match '[\\/]') {
        throw "unsafe file name in ${source}: $name"
    }
    $full = [IO.Path]::GetFullPath([IO.Path]::Combine($rootFull, $name))
    if (-not $full.StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase)) {
        throw "file escapes release directory in ${source}: $name"
    }
    return $full
}

$feeds = @(Get-ChildItem $Directory -Filter 'releases.*.json' -File)
if (-not $feeds) { throw 'no release feed' }
foreach ($feed in $feeds) {
    foreach ($asset in (Get-Content $feed.FullName -Raw -Encoding utf8 | ConvertFrom-Json).Assets) {
        $file = Assert-SafeChild $asset.FileName $feed.Name
        if (-not (Test-Path $file)) { throw "$($feed.Name) announces a missing file: $($asset.FileName)" }
        if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $asset.SHA256) { throw "hash of $($asset.FileName) differs from $($feed.Name)" }
        "ok: $($feed.Name) -> $($asset.FileName)"
    }
}

if ($RequireSignature) {
    $root = Split-Path $PSScriptRoot
    $publicKey = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw -Encoding utf8)).SelectSingleNode('//EvoMuteUpdatePublicKey').InnerText.Trim()
    if ($publicKey) {
        dotnet run --project (Join-Path $root 'tools/EvoMute.Sign') -c Release -- verify (Resolve-Path $Directory).Path $publicKey
        if ($LASTEXITCODE) { throw 'a release without a valid signature cannot be installed by the program' }
    }
    elseif ($AllowUnsigned) {
        'WARNING: no public key in Directory.Build.props and -AllowUnsigned specified'
    }
    else {
        throw 'no EvoMuteUpdatePublicKey in Directory.Build.props; pass -AllowUnsigned only for unsigned dev/beta checks'
    }
}

$sums = Join-Path $Directory 'SHA256SUMS.txt'
if (-not (Test-Path $sums)) { throw 'missing required SHA256SUMS.txt' }
$listed = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($line in Get-Content $sums -Encoding utf8) {
    if (-not $line) { continue }
    $hash, $name = $line -split '  ', 2
    $file = Assert-SafeChild $name 'SHA256SUMS.txt'
    if (-not (Test-Path $file)) { throw "SHA256SUMS.txt lists missing file: $name" }
    if ((Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash.ToLowerInvariant()) { throw "checksum of $name differs" }
    [void]$listed.Add($name)
}
foreach ($actual in Get-ChildItem $Directory -File | Where-Object Name -ne 'SHA256SUMS.txt') {
    if (-not $listed.Contains($actual.Name)) { throw "unlisted file in release directory: $($actual.Name)" }
}
'ok: SHA256SUMS.txt (complete)'

$notices = Join-Path $Directory 'THIRD-PARTY-NOTICES.txt'
if (-not (Test-Path $notices)) { throw 'missing required THIRD-PARTY-NOTICES.txt' }
# MIT and the like require the text itself, not only the name of the licence.
if (Select-String $notices -Pattern '^Licensed under (MIT|Apache-2\.0|BSD-\d-Clause)\.' -Quiet) { throw 'a notice names a licence without its text' }
'ok: THIRD-PARTY-NOTICES.txt'

$notesFile = Join-Path $Directory 'RELEASE_NOTES.md'
if (-not (Test-Path $notesFile)) { throw 'missing required RELEASE_NOTES.md' }
'ok: RELEASE_NOTES.md'

$sboms = @(Get-ChildItem $Directory -Filter '*.sbom.cdx.json' -File)
if (-not $sboms) { throw 'missing required CycloneDX SBOM (*.sbom.cdx.json)' }
foreach ($sbom in $sboms) {
    $doc = Get-Content $sbom.FullName -Raw -Encoding utf8 | ConvertFrom-Json
    $version = $doc.metadata.component.version
    if ($version -eq '0.0.0') { throw "$($sbom.Name) does not say which version it describes" }
    if ($doc.metadata.component.'bom-ref' -like '*@0.0.0') { throw "$($sbom.Name) has stale @0.0.0 bom-ref" }
    $unlicensed = @($doc.components | Where-Object { -not $_.PSObject.Properties['licenses'] -or -not $_.licenses })
    if ($unlicensed) { throw "$($sbom.Name) has components without licenses: $(($unlicensed | ForEach-Object name) -join ', ')" }
    "ok: $($sbom.Name) ($version)"
}

# Catch UTF-8 mojibake across generated text artifacts.
$textArtifacts = @($notices, $notesFile) + ($sboms.FullName) + ($feeds.FullName)
foreach ($artifact in $textArtifacts) {
    $content = [IO.File]::ReadAllText($artifact, [Text.UTF8Encoding]::new($false))
    if ($content -match '\u00c2\u00a9|\u00e2\u20ac|\u0139\u201a') { throw "UTF-8 mojibake detected in $(Split-Path $artifact -Leaf)" }
}
'ok: UTF-8 encoding clean'
