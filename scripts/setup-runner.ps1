<#
.SYNOPSIS
  Makes this computer run the Windows jobs of the GitHub workflows of this repository.
.DESCRIPTION
  Downloads the GitHub Actions runner from github.com/actions/runner, checks its SHA-256, registers it for this repository
  and sets the repository variable RUNNER, which the workflows read. No service is installed: jobs run while run.cmd runs,
  with the rights of the user who started it.
  Never keep a runner registered on a public repository: a pull request from a fork could run code on this computer.
  -ForOneRelease allows a public repository for the time of one release. It requires approval for the workflows of all
  external contributors; approve none while the runner is registered, and run -Remove as soon as the release is done.
.EXAMPLE
  pwsh scripts/setup-runner.ps1            # install, register and start (Ctrl+C stops it)
  pwsh scripts/setup-runner.ps1 -ForOneRelease   # public repository: release, then -Remove
  pwsh scripts/setup-runner.ps1 -Remove    # unregister; the workflows go back to GitHub's runners
#>
param([string]$Folder = (Join-Path $env:USERPROFILE 'actions-runner-evomute'), [switch]$Remove, [switch]$ForOneRelease)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Set-Location (Split-Path $PSScriptRoot)

$repository = gh repo view --json nameWithOwner,visibility | ConvertFrom-Json
$name = $repository.nameWithOwner

if ($Remove) {
    if (gh variable list --json name --jq '.[].name' | Where-Object { $_ -eq 'RUNNER' }) { gh variable delete RUNNER }
    if (Test-Path "$Folder\config.cmd") {
        & "$Folder\config.cmd" remove --token (gh api -X POST "repos/$name/actions/runners/remove-token" --jq .token)
    }
    "Unregistered. The folder $Folder can be deleted."
    return
}

if ($repository.visibility -ne 'PRIVATE') {
    if (-not $ForOneRelease) { throw "$name is not private; a self-hosted runner is not safe there. See -ForOneRelease." }
    $approval = gh api "repos/$name/actions/permissions/fork-pr-contributor-approval" --jq .approval_policy
    if ($approval -ne 'all_external_contributors') { throw "Require approval for all external contributors first; now: $approval" }
}

$arch = $env:PROCESSOR_ARCHITECTURE -eq 'ARM64' ? 'arm64' : 'x64'
if (-not (Test-Path "$Folder\config.cmd") -or -not (Test-Path "$Folder\run.cmd")) {
    $release = gh api repos/actions/runner/releases/latest | ConvertFrom-Json
    $asset = $release.assets | Where-Object name -Match "^actions-runner-win-$arch-[\d.]+\.zip$"
    New-Item -ItemType Directory -Force $Folder | Out-Null
    $zip = Join-Path $Folder $asset.name
    "Downloading $($asset.name), $([math]::Round($asset.size / 1MB)) MB"
    Invoke-WebRequest $asset.browser_download_url -OutFile $zip
    if ("sha256:$((Get-FileHash $zip -Algorithm SHA256).Hash)" -ne $asset.digest) { throw 'SHA-256 of the download differs' }
    Expand-Archive $zip $Folder -Force
    Remove-Item $zip
}
if (-not (Test-Path "$Folder\.runner")) {
    & "$Folder\config.cmd" --unattended --replace --url "https://github.com/$name" --name "evomute-$arch" `
        --token (gh api -X POST "repos/$name/actions/runners/registration-token" --jq .token)
}

gh variable set RUNNER --body self-hosted
"The runner starts. Leave this window open; in another one, for example:  gh workflow run CI"
& "$Folder\run.cmd"
