# Release readiness, EvoMute

2026-12-25, version 2.5.0. GO only where the area was verified. The table for
2.2.0 that was here is in the history of this file.

| Area | Verified | Not verified or open |
|---|---|---|
| Source code | Release build without warnings; unit and view model tests (counts in `TEST_REPORT.md`); audit items D2, D3, D6, D7 fixed since 2.4.0 (`CHANGELOG.md`) | - |
| Package | x64 package builds, its portable zip starts and stops cleanly (`scripts/smoke-test.ps1`); notices carry the licence texts; SBOM has the version (R1, R2) | files are not Authenticode signed; `Setup.exe` not run by hand for this state; ARM64 never run |
| Updates | an installed copy updated itself from GitHub, 2.4.1 to 2.4.2, on one computer | release signature: no key exists yet, so updates are accepted unsigned (D4) |
| Audio on hardware | the automated hardware tests, crash test and latency with replayed speech, on one output (see `TEST_REPORT.md`) | microphone, Bluetooth headsets, games, calls, sleep, sign-out, 24 hours |
| Repository | public; a runner is registered only for a release | origin of `tests/EvoMute.IntegrationTests/Data/silero-test.wav` is not documented (R3) |

**Verdict:** fine as a free, unsigned release for people who accept the SmartScreen warning. Not yet something to call
validated on hardware: the last row but one decides that.

## What only the owner can do

1. Create the signing key and put the public key into `Directory.Build.props` (`RELEASE.md`, "Signing releases").
2. Merge the release branch into `main`, or set the repository variable `RELEASE_BRANCH`, before the next tag.
3. Run `MANUAL_TEST_PLAN.md` with a microphone, a Bluetooth headset, sleep and a long run.
4. Decide about an Authenticode certificate and about publishing to winget.
