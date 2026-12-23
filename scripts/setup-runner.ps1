<#
.SYNOPSIS
  Makes this computer run the Windows jobs of the GitHub workflows of this repository.
.DESCRIPTION
  Downloads the GitHub Actions runner from github.com/actions/runner, checks its SHA-256, registers it for this repository
  and sets the repository variable RUNNER, which the workflows read. No service is installed: jobs run while run.cmd runs,
  with the rights of the user who started it.
  Never keep a runner registered on a public repository: a pull request from a fork could run code on this computer.
.EXAMPLE
  pwsh scripts/setup-runner.ps1            # install, register and start (Ctrl+C stops it)
  pwsh scripts/setup-runner.ps1 -Remove    # unregister; the workflows go back to GitHub's runners
#>
param([string]$Folder = (Join-Path $env:USERPROFILE 'actions-runner-evomute'), [switch]$Remove)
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

if ($repository.visibility -ne 'PRIVATE') { throw "$name is not private; a self-hosted runner is not safe there." }

if (-not (Test-Path "$Folder\.runner")) {
    $arch = $env:PROCESSOR_ARCHITECTURE -eq 'ARM64' ? 'arm64' : 'x64'
    $release = gh api repos/actions/runner/releases/latest | ConvertFrom-Json
    $asset = $release.assets | Where-Object name -Match "^actions-runner-win-$arch-[\d.]+\.zip$"
    New-Item -ItemType Directory -Force $Folder | Out-Null
    $zip = Join-Path $Folder $asset.name
    "Downloading $($asset.name), $([math]::Round($asset.size / 1MB)) MB"
    Invoke-WebRequest $asset.browser_download_url -OutFile $zip
    if ("sha256:$((Get-FileHash $zip -Algorithm SHA256).Hash)" -ne $asset.digest) { throw 'SHA-256 of the download differs' }
    Expand-Archive $zip $Folder -Force
    Remove-Item $zip
    & "$Folder\config.cmd" --unattended --replace --url "https://github.com/$name" --name "evomute-$arch" `
        --token (gh api -X POST "repos/$name/actions/runners/registration-token" --jq .token)
}

gh variable set RUNNER --body self-hosted
"The runner starts. Leave this window open; in another one, for example:  gh workflow run CI"
& "$Folder\run.cmd"
