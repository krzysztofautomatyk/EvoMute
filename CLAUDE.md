# EvoMute

Windows tray application that mutes audio output while the user speaks. .NET 11, WinForms, Core Audio, Silero VAD.
See ARCHITECTURE.md for the design and DECISIONS.md for the reasons.

## Commands

```powershell
dotnet build EvoMute.slnx -c Release
dotnet test --project tests/EvoMute.UnitTests -c Release
dotnet test --project tests/EvoMute.IntegrationTests -c Release --filter-not-trait "Category=Hardware"
pwsh scripts/publish.ps1        # installers, zips, SBOM, checksums in artifacts/release
```

Tests with `Category=Hardware`, `EvoMute.Bench latency` and `scripts/crash-test.ps1` mute the real default output for a moment.
Interrupting them can leave it muted; `EvoMute.exe --restore` with the same `EVOMUTE_DATA_DIR` undoes it.

## Rules

* Audio must never stay muted. Write the journal before changing the system, and undo on every exit path.
* The user's own volume and mute changes always win over a restore.
* Only the coordinator's worker thread touches the state machine, the detector and `VolumeController`.
* No network code, no audio on disk, no microphone playback.
* The method order in `CoreAudioInterop.cs` is the COM vtable order.
* Record only measured results in docs/TEST_REPORT.md; mark everything else NOT VERIFIED.
* User interface texts go to `src/EvoMute.App/Languages/en.json` and `pl.json`; a test checks that both are complete.
* Set `EVOMUTE_INSTANCE` together with `EVOMUTE_DATA_DIR` for test copies, or they share the real autostart entry.
* Names of installers, portable zips, update packages and the SBOM always contain the version
  (`EvoMute-2.1.0-Setup-win-x64.exe`).
* Warnings are errors. `EVOMUTE_DATA_DIR` redirects settings, journal and logs; `EVOMUTE_DEBUG=1` logs state changes.
