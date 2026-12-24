# Building EvoMute

Needs Windows 10 or 11 and the .NET SDK of `global.json` (11.0). Nothing else for the application.

```powershell
dotnet restore EvoMute.slnx --locked-mode
dotnet build EvoMute.slnx -c Release
dotnet test --project tests/EvoMute.UnitTests -c Release
dotnet test --project tests/EvoMute.Wpf.Tests -c Release
dotnet test --project tests/EvoMute.IntegrationTests -c Release --filter-not-trait "Category=Hardware"
```

Run the new application with data of its own, so that a test copy does not touch your settings or autostart:

```powershell
$env:EVOMUTE_DATA_DIR = "$env:TEMP\evomute-dev"; $env:EVOMUTE_INSTANCE = "EvoMuteDev"; dotnet run --project src/EvoMute.App.Wpf
```

| Command | Result |
|---|---|
| `pwsh scripts/publish.ps1` | the whole release for x64 and ARM64 in `artifacts/release` |
| `pwsh scripts/pack-velopack.ps1 -Version 2.0.0-beta.2 -Channel beta` | one Velopack package in `artifacts/velopack` |
| `pwsh scripts/verify-release.ps1 -Directory artifacts/release` | checks feeds, packages and checksums |
| `pwsh scripts/bench-app.ps1 -Exe <exe>` | start time, idle CPU and memory, without touching audio |
| `pwsh scripts/smoke-test.ps1 -Zip <portable zip>` | starts the packaged program, switched off, and checks its log |
| `pwsh scripts/winget-manifest.ps1 -Version <version>` | the winget manifest of a published release in `artifacts/winget` |
| `pwsh scripts/sign-release.ps1 -Tag v<version> -Key <key.pem>` | signs the draft release, see RELEASE.md |

## Running the workflows on your own computer

`pwsh scripts/setup-runner.ps1` registers this computer as a runner of the (private) repository and starts it; the Windows jobs of
CI and Release then run here while that window is open. It needs the GitHub CLI, signed in as an administrator of the repository.
`-Remove` undoes it; do that before the repository becomes public. The secret scan still runs on GitHub's servers.

`EVOMUTE_DEBUG=1` logs state changes. Tests with `Category=Hardware`, `EvoMute.Bench latency` and `scripts/crash-test.ps1`
mute the real default output for a moment.
