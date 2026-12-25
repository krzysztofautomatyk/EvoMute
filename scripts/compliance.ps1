#requires -Version 7.0
<#
.SYNOPSIS
  Audits licences of every shipped NuGet package, then writes the SBOM (CycloneDX) and THIRD-PARTY-NOTICES.txt.
  Fails on a licence that is not explicitly allowed.
#>
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    # The shipped application.
    [string]$App = 'src/EvoMute.App.Wpf/EvoMute.App.Wpf.csproj'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
Set-Location $root
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null

$utf8NoBom = [Text.UTF8Encoding]::new($false)
$allowed = 'MIT', 'Apache-2.0', 'BSD-2-Clause', 'BSD-3-Clause'
# Packages that ship a licence file instead of an SPDX id; the text was reviewed and is checked here.
$reviewed = @{ 'Microsoft.ML.OnnxRuntime' = 'MIT License'; 'Microsoft.ML.OnnxRuntime.Managed' = 'MIT License' }

dotnet restore $App --locked-mode -v q -nr:false
$assets = Get-Content (Join-Path (Split-Path $App) 'obj/project.assets.json') -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
$cache = @($assets.packageFolders.Keys)[0]
$notices = [Text.StringBuilder]::new()
[void]$notices.AppendLine('EvoMute includes the following third-party components.')

# For packages that name the licence but do not carry its text.
$mit = @'
Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation
files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy,
modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software
is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE,
ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
'@

function Add-Notice([string]$title, [string]$text) {
    [void]$notices.AppendLine().AppendLine('=' * 78).AppendLine($title).AppendLine('=' * 78).AppendLine($text.Trim())
}

foreach ($key in $assets.libraries.Keys | Sort-Object) {
    $library = $assets.libraries[$key]
    if ($library.type -ne 'package') { continue }
    $id, $packageVersion = $key -split '/'
    $folder = Join-Path $cache $library.path
    [xml]$nuspec = Get-Content (Get-ChildItem $folder -Filter *.nuspec).FullName -Raw -Encoding utf8
    $license = $nuspec.package.metadata.license
    $licenseFile = Get-ChildItem $folder -File | Where-Object Name -match '^LICENSE' | Select-Object -First 1
    $text = if ($licenseFile) { [IO.File]::ReadAllText($licenseFile.FullName, $utf8NoBom) } else { $null }
    if ($license.type -eq 'expression' -and $license.InnerText -in $allowed) {
        $name = $license.InnerText
    }
    elseif ($reviewed.ContainsKey($id) -and $text -match $reviewed[$id]) {
        $name = $reviewed[$id]
    }
    else {
        throw "Licence of $key is not allowed or was not reviewed: $($license.InnerText)"
    }
    Write-Host "licence ok: $key ($name)"
    if (-not $text) {
        $holder = $nuspec.package.metadata['copyright']?.InnerText
        $holder ??= "Copyright (c) $($nuspec.package.metadata['authors'].InnerText)"
        if ($name -ne 'MIT') { throw "No licence text for $key ($name)" }
        $text = "$holder`n`n$mit"
    }
    Add-Notice "$id $packageVersion - $name" $text
    Get-ChildItem $folder -File | Where-Object Name -match '^ThirdPartyNotices' | ForEach-Object {
        Add-Notice "$id - third-party notices" ([IO.File]::ReadAllText($_.FullName, $utf8NoBom))
    }
}

$model = 'src/EvoMute.Vad/Models/silero_vad_16k_op15.onnx'
$expectedModelHash = '59892301a48e373121ff29ef512598b4e5ff7ebba1a461e05d490fb3c21b354b'
$actualModelHash = (Get-FileHash $model -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualModelHash -ne $expectedModelHash) {
    throw "Silero VAD model hash mismatch: expected $expectedModelHash, got $actualModelHash"
}

# Update.exe and Setup.exe come from Velopack; the Rust libraries inside them are listed by that project, not here.
Add-Notice 'Silero VAD v6.3 (speech detection model) - MIT' ([IO.File]::ReadAllText((Resolve-Path 'licenses/silero-vad.LICENSE.txt'), $utf8NoBom))
$dotnet = Split-Path (Get-Command dotnet).Source
Add-Notice '.NET runtime and Windows Desktop runtime - Microsoft .NET Library License (binaries for Windows)' ([IO.File]::ReadAllText("$dotnet/LICENSE.txt", $utf8NoBom))
Add-Notice '.NET runtime - third-party notices' ([IO.File]::ReadAllText("$dotnet/ThirdPartyNotices.txt", $utf8NoBom))
[IO.File]::WriteAllText("$OutputDirectory/THIRD-PARTY-NOTICES.txt", $notices.ToString(), $utf8NoBom)

dotnet tool restore | Out-Null
dotnet tool run dotnet-CycloneDX -- $App -o $OutputDirectory -fn EvoMute.sbom.cdx.json -F Json | Out-Null

# The model is a file, not a package, and the runtime is bundled by publishing, so both are added by hand.
$sbomPath = "$OutputDirectory/EvoMute.sbom.cdx.json"
$sbom = [IO.File]::ReadAllText($sbomPath, $utf8NoBom) | ConvertFrom-Json -AsHashtable
$version = (dotnet msbuild $App -getProperty:Version).Trim()
$sbom.metadata.component.version = $version
if ($sbom.metadata.component.ContainsKey('bom-ref')) {
    $sbom.metadata.component['bom-ref'] = "EvoMute.App.Wpf@$version"
}
if ($sbom.ContainsKey('dependencies') -and $sbom.dependencies) {
    foreach ($dep in $sbom.dependencies) {
        if ($dep.ref -and $dep.ref -like '*@0.0.0') {
            $dep.ref = $dep.ref -replace '@0\.0\.0$', "@$version"
        }
    }
}

foreach ($component in $sbom.components) {
    if ($reviewed.ContainsKey($component.name) -and (-not $component.ContainsKey('licenses') -or -not $component.licenses)) {
        $component['licenses'] = @(@{ license = @{ id = 'MIT' } })
    }
}

$sbom.components = @($sbom.components) + @(
    [ordered]@{
        type = 'machine-learning-model'; name = 'silero-vad'; version = '6.3'
        licenses = @(@{ license = @{ id = 'MIT' } }); purl = 'pkg:github/snakers4/silero-vad@v6.3'
        hashes = @(@{ alg = 'SHA-256'; content = $actualModelHash })
    },
    [ordered]@{
        type = 'framework'; name = 'Microsoft.NETCore.App and Microsoft.WindowsDesktop.App'; version = (dotnet msbuild $App -getProperty:BundledNETCoreAppPackageVersion).Trim()
        licenses = @(@{ license = @{ name = 'Microsoft .NET Library License'; url = 'https://dotnet.microsoft.com/dotnet_library_license.htm' } })
    })
[IO.File]::WriteAllText($sbomPath, ($sbom | ConvertTo-Json -Depth 32), $utf8NoBom)
