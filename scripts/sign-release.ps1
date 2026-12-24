# Signs the update feeds of a draft release with your own key, before you publish it. Run it where the key is, not on
# the build computer. Make the key once: dotnet run --project tools/EvoMute.Sign -- new-key D:\keys\evomute.pem
#   pwsh scripts/sign-release.ps1 -Tag v2.5.0 -Key D:\keys\evomute.pem
# It replaces the feeds and SHA256SUMS.txt of the draft; the packages stay as they are.
param([Parameter(Mandatory)][string]$Tag, [Parameter(Mandatory)][string]$Key)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot

if (-not (gh release view $Tag --json isDraft | ConvertFrom-Json).isDraft) { throw "$Tag is published already" }
$folder = Join-Path ([IO.Path]::GetTempPath()) "evomute-sign-$Tag"
if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
gh release download $Tag --dir $folder
# Your key vouches for this version of this program only, whatever the feeds of the draft claim.
foreach ($feed in Get-ChildItem $folder -Filter 'releases.*.json') {
    foreach ($asset in (Get-Content $feed.FullName -Raw | ConvertFrom-Json).Assets) {
        if ($asset.PackageId -cne 'EvoMuteApp' -or "v$($asset.Version)" -cne $Tag) {
            throw "$($feed.Name) offers $($asset.PackageId) $($asset.Version), not EvoMute $Tag"
        }
    }
}
dotnet run --project "$root/tools/EvoMute.Sign" -c Release -- sign $folder (Resolve-Path $Key).Path
& "$PSScriptRoot/verify-release.ps1" -Directory $folder -RequireSignature
gh release upload $Tag @((Get-ChildItem $folder -Filter 'releases.*.json').FullName) "$folder/SHA256SUMS.txt" --clobber
Remove-Item $folder -Recurse -Force
"Signed. Check the draft and publish it."
