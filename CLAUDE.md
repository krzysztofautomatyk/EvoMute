# EvoMute

Windows tray application that mutes audio output while the user speaks. .NET 11, WPF (tray icon from WinForms), Core Audio, Silero VAD.
See ARCHITECTURE.md for the design and DECISIONS.md for the reasons.

## Commands

```powershell
dotnet build EvoMute.slnx -c Release
dotnet test --project tests/EvoMute.UnitTests -c Release
dotnet test --project tests/EvoMute.IntegrationTests -c Release --filter-not-trait "Category=Hardware"
pwsh scripts/publish.ps1        # installers, zips, SBOM, checksums in artifacts/release
```

Tests with `Category=Hardware`, `EvoMute.Bench latency` and `scripts/crash-test.ps1` mute the real default output for a moment.
Interrupting them can leave it muted; `EvoMute.Wpf.exe --restore` with the same `EVOMUTE_DATA_DIR` undoes it.

## Rules

* Audio must never stay muted. Write the journal before changing the system, and undo on every exit path.
* The user's own volume and mute changes always win over a restore.
* Only the coordinator's worker thread touches the state machine, the detector and `VolumeController`.
* No network code except the update check (`src/EvoMute.Updates` and `VelopackBackend`); no audio on disk, no microphone
  playback.
* The method order in `CoreAudioInterop.cs` is the COM vtable order.
* Record only measured results in docs/TEST_REPORT.md; mark everything else NOT VERIFIED.
* User interface texts go to `src/EvoMute.Infrastructure/Languages/en.json` and `pl.json`; a test checks that both are complete.
* Set `EVOMUTE_INSTANCE` together with `EVOMUTE_DATA_DIR` for test copies, or they share the real autostart entry.
* Names of installers, portable zips, update packages and the SBOM always contain the version
  (`EvoMute-2.1.0-Setup-win-x64.exe`).
* Warnings are errors. `EVOMUTE_DATA_DIR` redirects settings, journal and logs; `EVOMUTE_DEBUG=1` logs state changes.

## Releases and test copies

* Releases are built on this computer by the local GitHub Actions runner (`scripts/setup-runner.ps1`, repository variable
  `RUNNER`), never on GitHub's hosted runners. Before pushing a `v*` tag, check that the runner is online and `RUNNER` is set;
  if not, stop and tell the user. The repository is public, so keep the runner registered only while the release runs. Start it with
  `pwsh scripts/setup-runner.ps1 -ForOneRelease` and run `-Remove` afterwards.
* Only a build made with `-UpdateRepository` (the `Release` workflow does this) can find updates on GitHub. Never leave a local
  build as the user's installed copy.
* `EvoMuteTest` (`scripts/try-update.ps1`) runs beside the real program and mutes a second time.
  Uninstall it when the test ends: no process, no `EvoMuteTest` entry under `HKCU\...\CurrentVersion\Run`.
* Before saying that an update will reach the user, check which copies are running and installed on this computer, their
  versions and their autostart entries.
