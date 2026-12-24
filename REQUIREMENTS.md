# Requirements audit

Status: **DONE** = implemented and verified here. **DONE, NV** = implemented and unit-tested or built, but the real-world part is
NOT VERIFIED. **NOT VERIFIED** = needs people, hardware or time that were not available. Evidence is in
[docs/TEST_REPORT.md](docs/TEST_REPORT.md).

| Section | Requirement | Status | Notes |
|---|---|---|---|
| 2 | Mute on speech, restore after a delay, any application | DONE, NV | Speech trigger with music and real dictation was not observed. The headset trigger was, see below. |
| 2 | Mute while the headset microphone is in use, until A2DP is back | DONE | Added in 1.2 to 1.4; three real dictations in the log of 1.3.0, one headset model |
| 2 | No muting during calls | DONE, NV | A program named Zoom was recognised; no real call was held |
| 2 | Microphone stays usable by others, never played back | DONE, NV | Shared mode, no playback code. A parallel ChatGPT dictation was not tried. |
| 3 | Stack | DONE | .NET 11.0.100 stable, WPF with a WinForms tray icon, own Core Audio interop (D3) |
| 4 | Modular structure | DONE | `RecoveryService` is part of `VolumeController` (ARCHITECTURE.md) |
| 5 | Comparison of three detectors, real VAD, offline | DONE | D1 |
| 6 | Device lists, selection, default tracking | DONE | |
| 6 | Hot-plug, USB, Bluetooth reconnect, sleep | DONE, NV | Unit-tested with simulated devices |
| 6 | Modes A, B, C | DONE | Verified on real outputs |
| 6 | Sessions created while muted | DONE, NV | Notification plus 500 ms check; unit-tested |
| 7 | State machine | DONE | One worker thread, no parallel changes |
| 8 | Configuration, atomic write | DONE | Activation 60 ms, sensitivity 0.5 and listening only during dictation differ from the specification (D2) |
| 9 | Tray icon, four shapes, menu | DONE, NV | Icons tested by shape; the menu was not clicked through by hand |
| 10 | Settings window, PL and EN, dark theme | DONE | Checked in screenshots |
| 10 | Light theme, scaling above 100 % | DONE, NV | Uses framework support; not looked at |
| 10 | More languages, recent mutes, diagnostic report | DONE | Added in 1.1.0 |
| 11 | Autostart, single instance, no administrator | DONE, NV | The registered command was tested, a real sign-in was not |
| 12 | Independent microphone and output, honest A2DP/HFP notes | DONE | Warning in the window and README |
| 13 | Journal, watchdog, recovery, user changes win | DONE | Killed-process tests in all three modes |
| 14 | Offline, no recording, notices, SBOM | DONE | |
| 15 | Performance | DONE, NV | Working set up to 107 MB with the settings open, above the 100 MB target; private memory about 38 MB. 24 h not run. |
| 16 | Automated tests | DONE | |
| 16 | Manual scenarios | NOT VERIFIED | TEST_PLAN.md |
| 17 | x64 installer and portable zip | DONE | |
| 17 | ARM64 | DONE, NV | Built, never run: no ARM64 machine |
| 17 | Windows 10 22H2 | NOT VERIFIED | Installer allows build 19045 and later; tested on Windows 11 only |
| 17 | Checksums, instructions | DONE | README.md |
| 18 | GitHub Actions | DONE, NV | The same commands ran locally; the workflow itself has not run because there is no repository yet |
