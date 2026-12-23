# Security audit, EvoMute 2.2.0

2026-12-23, commit `3b1685a`. Independent review by reading the code, the build output and GitHub (read only). No attack was
carried out. This file lists unfixed weaknesses: decide whether it belongs in a public repository.

"Re-checked" means the lead auditor confirmed the point directly; "reviewer" means a read-only reviewer traced it in the code and
it was not reproduced.

## Status after fixes (2026-12-23)

Fixed in the source, not in the published 2.2.0 packages: S4, S5, S6, S8 (settings saved before the update are restored by an
automatic rollback), S10, S12. Partly: S7 (closing the program no longer counts; a killed process still does), S9 (the
downloaded package is verified again before installing; the rollback package is still applied without a checksum). Open: S1
(needs a certificate, `UPDATE_SECURITY.md`), S3, S11. S2: reported resolved by another session (runner unregistered), not
checked here. The rollback was not tried in an installed build.

## Verdict: FAIL (unsigned auto-update, repository not safe to publish as it is)

## Findings

| # | Severity | Finding | Evidence | Checked |
|---|---|---|---|---|
| S1 | High | No publisher authenticity. Hash and size come from the same feed as the package; no feed signature, Authenticode or attestation. Whoever controls the GitHub account controls what `InstallWhenIdle` runs silently. | `src/EvoMute.Updates.Velopack/VelopackBackend.cs:88-101`, `src/EvoMute.Updates/UpdateCoordinator.cs:73-76`; both `Setup.exe` report `NotSigned` | re-checked |
| S2 | High, before publication | A self-hosted runner is registered and online, repository variable `RUNNER=self-hosted`. In a public repository a fork pull request can edit the workflow and run code on that computer; the guard in `ci.yml` is part of the file the fork can change. | `gh variable list`, `gh api .../actions/runners` | re-checked (state), reviewer (bypass) |
| S3 | High, before publication | Existing Actions logs contain the Windows profile path (89 matches in run 51247580257) and the machine name. They become public with the repository. | `gh run view 51247580257 --log` | re-checked |
| S4 | Medium | A version that crashes before `UpdateStartup.OnStart` is never counted, so never rolled back. Dependency construction, migration, settings, devices, watchdog and theme loading all run first. | `src/EvoMute.App.Wpf/Program.cs:40-55`, `src/EvoMute.Infrastructure/AppHost.cs:59-112` | re-checked |
| S5 | Medium | A counted crash is not restarted; rollback happens only on the third start by the user or autostart. | `src/EvoMute.Updates/UpdateStartup.cs:20,44-46` | re-checked |
| S6 | Medium | Rollback is attempted once: `RollingBack` is stored before the attempt, so a failed `RollBackAfterExit` leaves the broken version. | `UpdateStartup.cs:39-46`, `Program.cs:60-68` | re-checked |
| S7 | Medium | Health check is "alive for 15 s and state not Error". Two sign-outs or exits within 15 s roll back a good version and mark it skipped. | `Program.cs` timer, `UpdateStartup.cs:34` | reviewer |
| S8 | Medium | A rollback can reset settings: `settings.before-update.json` is written but never restored, and an enum value unknown to the old version replaces the whole file with defaults (a `.bad` copy stays). | `src/EvoMute.App.Wpf/Updating.cs:93`, `src/EvoMute.Core/Settings.cs:262-292` | reviewer |
| S9 | Low | Package hash is verified after download, not again before installation; the rollback package is applied with `FromNupkgNoChecksum`. Needs same-user write access. | `UpdateCoordinator.cs:127-132`, `VelopackBackend.cs:133-135` | reviewer |
| S10 | Low | The test-feed prefix `http://127.0.0.1` also matches `127.0.0.1.example.com`; reachable only with a non-production package id. | `VelopackBackend.cs:160` | re-checked |
| S11 | Low | Any process of the same session can signal `Local\<instance>.Exit` and close the program (audio is restored). | `AppHost.cs:216-240` | reviewer |
| S12 | Low | `PRIVACY.md` says "no build has one yet" about the release address; 2.2.0 has it built in and checks on its own. | `PRIVACY.md`, `EvoMute.Wpf.dll` of all packages | re-checked |

Private vulnerability reporting, on which `SECURITY.md` relies, is not enabled (API returns 404). Branch protection is not
available on a private repository of this plan.

## Holds up

* Audio is restored before an installation and the installation is refused when that fails
  (`ApplicationCoordinator.PrepareForUpdateAsync`, `UpdateCoordinator.cs:202-230`).
* `SetAutoApplyOnStartup(false)`; installer hooks stop the running copy and restore.
* Feed checks: package id, channel per architecture, no deltas, no downgrade, no beta on stable.
* Network code only in the Velopack adapter; ONNX Runtime telemetry is disabled; no audio written to disk.
* No token in the application. No secrets, real e-mail addresses or keys in the history (reviewer scan of all refs; CI gitleaks
  passed).
* Actions pinned by commit, `contents: read` by default.
* No personal path and no `.pdb` in the shipped packages (re-checked for `EvoMute.Wpf.dll`).

## Order of work

1. Before publication: unregister the runner, delete old Actions runs, enable vulnerability reporting.
2. Before updates are trusted: sign packages or the feed; verify again before applying.
3. Move the health check to the very start; allow a second rollback attempt; restore settings on rollback.
4. Correct `PRIVACY.md`.
