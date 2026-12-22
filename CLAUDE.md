# VoiceMute

Windows tray application that mutes audio output while the user speaks. .NET 11, WinForms, Core Audio, Silero VAD.
See ARCHITECTURE.md for the design and DECISIONS.md for the reasons.

## Commands

```powershell
dotnet build VoiceMute.slnx -c Release
dotnet test --project tests/VoiceMute.UnitTests -c Release
dotnet test --project tests/VoiceMute.IntegrationTests -c Release --filter-not-trait "Category=Hardware"
pwsh scripts/publish.ps1        # installers, zips, SBOM, checksums in artifacts/release
```

Tests with `Category=Hardware`, `VoiceMute.Bench latency` and `scripts/crash-test.ps1` mute the real default output for a moment.
Interrupting them can leave it muted; `VoiceMute.exe --restore` with the same `VOICEMUTE_DATA_DIR` undoes it.

## Rules

* Audio must never stay muted. Write the journal before changing the system, and undo on every exit path.
* The user's own volume and mute changes always win over a restore.
* Only the coordinator's worker thread touches the state machine, the detector and `VolumeController`.
* No network code, no audio on disk, no microphone playback.
* The method order in `CoreAudioInterop.cs` is the COM vtable order.
* Record only measured results in docs/TEST_REPORT.md; mark everything else NOT VERIFIED.
* User interface texts go to `src/VoiceMute.App/Languages/en.json` and `pl.json`; a test checks that both are complete.
* Set `VOICEMUTE_INSTANCE` together with `VOICEMUTE_DATA_DIR` for test copies, or they share the real autostart entry.
* Warnings are errors. `VOICEMUTE_DATA_DIR` redirects settings, journal and logs; `VOICEMUTE_DEBUG=1` logs state changes.
