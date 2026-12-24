<#
.SYNOPSIS
  Makes this computer run the Windows jobs of the GitHub workflows of this repository.
.DESCRIPTION
  Downloads the GitHub Actions runner from github.com/actions/runner, checks its SHA-256, registers it for this repository
  and sets the repository variable RUNNER, which the workflows read. No service is installed: jobs run while run.cmd runs,
  with the rights of the user who started it.
  Never keep a runner registered on a public repository: a pull request from a fork could run code on this computer.
  -ForOneRelease allows a public repository for the time of one release. It requires approval for the workflows of all
  external contributors; approve none while the runner is registered. The runner is registered for one job at a time
  (ephemeral), twice: for the build and the draft of one release. Then it unregisters and removes RUNNER by itself.
  Start it, then push the tag; push nothing else meanwhile, another job would take one of the two places.
.EXAMPLE
  pwsh scripts/setup-runner.ps1            # install, register and start (Ctrl+C stops it)
  pwsh scripts/setup-runner.ps1 -ForOneRelease   # public repository: two jobs, then gone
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
function Register-Runner([string[]]$Options) {
    & "$Folder\config.cmd" --unattended --replace --url "https://github.com/$name" --name "evomute-$arch" @Options `
        --token (gh api -X POST "repos/$name/actions/runners/registration-token" --jq .token)
}

# What config.cmd leaves behind; with these files present it refuses to register again.
function Clear-Registration {
    foreach ($file in '.runner', '.credentials', '.credentials_rsaparams') {
        if (Test-Path "$Folder\$file") { Remove-Item "$Folder\$file" -Force }
    }
}

if ($ForOneRelease) {
    try {
        gh variable set RUNNER --body self-hosted
        foreach ($job in 'build', 'draft') {
            Clear-Registration
            Register-Runner '--ephemeral'
            "Waiting for the $job job of the release. Ctrl+C gives up and removes RUNNER."
            & "$Folder\run.cmd"
            if ($job -eq 'build') {
                # A failed build skips the draft job; a runner waiting for it would take whatever job comes next.
                $run = @(gh run list --workflow Release --limit 1 --json databaseId | ConvertFrom-Json)[0].databaseId
                $result = ''
                for ($i = 0; $i -lt 12 -and -not $result; $i++) {
                    Start-Sleep 5
                    $result = (gh run view $run --json jobs | ConvertFrom-Json).jobs |
                        Where-Object name -eq 'build' | ForEach-Object conclusion
                }
                if ($result -ne 'success') { "The build job did not succeed ($result); no runner for a draft."; break }
            }
        }
    }
    finally {
        gh variable delete RUNNER
        if (Test-Path "$Folder\.runner") {
            # Given up while waiting: unregister, or GitHub keeps listing the runner.
            try { & "$Folder\config.cmd" remove --token (gh api -X POST "repos/$name/actions/runners/remove-token" --jq .token) }
            catch { Write-Warning "Remove the runner by hand on GitHub: $_" }
        }
        Clear-Registration
    }
    "Done. Check that no runner is left: gh api repos/$name/actions/runners"
    return
}

if (-not (Test-Path "$Folder\.runner")) { Register-Runner }

gh variable set RUNNER --body self-hosted
"The runner starts. Leave this window open; in another one, for example:  gh workflow run CI"
& "$Folder\run.cmd"
