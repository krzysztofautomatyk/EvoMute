# Final audit, EvoMute 2.2.0 (specification phase 12, sections 52-53)

2026-12-23, commit and tag `3b1685a` / `v2.2.0`. Independent of `.planning/STATE.md`: code, own build and test runs, the release
files and GitHub (read only). Four read-only reviewers covered audio and concurrency, updates and privacy, WPF, and CI,
licences and repository; the lead auditor re-checked the points marked in this file and in `SECURITY_AUDIT.md`.

No code was changed. No output was muted, no installed copy or user data was touched.

Related: `RELEASE_READINESS.md`, `SECURITY_AUDIT.md`, `PERFORMANCE_REPORT.md`, `UI_UX_AUDIT.md`, `TEST_REPORT.md`,
`UPDATE_QUALIFICATION_REPORT.md`.

## Status after fixes (2026-12-23)

The tables below describe commit `3b1685a`. Fixed afterwards in the source, not in the published 2.2.0 packages:
D2, D3, D6, D7, D8, D10 (S4-S8), D11 (U2-U6), R1, R2, R6 (except the `CLAUDE.md` rule). Tests: 252 unit, 100 view model, 6
integration; no hardware tests. Open: D1 (depends on the repository being public; not rechecked here), D4, D5, D9, D12, the low
audio items, R3, R4, R5. The scores and the definition of done were not reassessed.

## Answers to the specific questions

| Question | Answer |
|---|---|
| Can an installed 2.2.0 download an update? | **No.** All four packages and both portable zips have `https://github.com/krzysztofautomatyk/EvoMute` built in; the repository is private; the application sends no token (`VelopackBackend.cs:161`); an anonymous request to the releases API and page returns 404. `EvoMuteUpdateRepository` is empty by default and was passed at packaging time. |
| Where do the published packages come from? | A local build. Run "Release" 51252062878 was cancelled by the owner account 38 s after the start, during Build; its draft job never ran. All 16 release assets have the same SHA-256 as the files in the local `artifacts/release`. |
| Do they match `SHA256SUMS.txt`? | **Yes**: all 15 listed files verify, and the list itself equals the published asset. |
| Is that provenance? | No. No CI built these files, no attestation, no Authenticode (`NotSigned`). The files carry no commit id, so "built from `3b1685a`" rests on timing only. |
| Why did "Verify published release" pass? | It downloads and discovers with `GH_TOKEN`; it says nothing about what a user without access can do. |
| Prerelease flag | 2.2.0 is a stable release marked Latest, with no hardware validation; its notes say the application works as 2.1.0 does. |
| `docs/sales/` | Tracked: a competitor table, planned price, legal to-do and VoiceMute store text, partly stale. No personal data. Not suitable for a public repository. |
| Personal data and secrets in Git history | None found in all refs; author is a placeholder identity. Personal data **is** in the Actions logs (S3). |
| Licences | MIT and an allow-list audit, SBOM and notices exist and cover the WPF application. Defects below (R1-R3). |

## Defects, by severity

### High

| # | Defect and sequence | Where | Checked |
|---|---|---|---|
| D1 | GitHub auto-update cannot work (above). | `VelopackBackend.cs:161` | re-checked |
| D2 | **Audio can stay muted after a crash.** Application A is muted by session, A is closed, EvoMute is killed. The watchdog finds no session, keeps the journal entry and exits; A starts muted until EvoMute runs again. The same for an unplugged device or a briefly locked journal. | `src/EvoMute.Core/VolumeController.cs:182-186,434-437,467-470`; `src/EvoMute.Infrastructure/AppHost.cs:149-171` | re-checked |
| D3 | Reset in settings deletes all own profiles and application rules; the question does not say so. | `SettingsViewModel.cs:409-419` | re-checked |
| D4 | No publisher authenticity for updates (S1). | `SECURITY_AUDIT.md` | re-checked |
| D5 | Self-hosted runner and personal data in logs block publication (S2, S3). | GitHub | re-checked |

### Medium

| # | Defect and sequence | Where | Checked |
|---|---|---|---|
| D6 | One closed application blocks installing updates: its journal entry stays, `HasPending` is true, preparation returns false until that application runs again or EvoMute restarts after 30 days. | `ApplicationCoordinator.cs:307`, `VolumeController.cs:146,195,469` | re-checked |
| D7 | A briefly unreadable `settings.json` is loaded as defaults and overwritten by the next change. | `Settings.cs:262-292` | reviewer |
| D8 | An unknown enum value (after rollback or downgrade) resets all settings. | `Settings.cs` | reviewer |
| D9 | Gaming: Discord is a default call program and pause-during-calls is on, so with Discord voice chat speech never mutes. The Gaming profile is a name without rules. | `Abstractions.cs:128-132`, `Profiles.cs` | reviewer |
| D10 | Health check and rollback gaps (S4-S8). | `UpdateStartup.cs`, `Program.cs` | re-checked in part |
| D11 | UI findings U2-U6. | `UI_UX_AUDIT.md` | reviewer |
| D12 | A startup exception before `Enable` can leave the program disabled with the microphone open. Plausible, trigger not shown. | `ApplicationCoordinator.cs:231-241` | reviewer |

### Low

A muted device that leaves and returns in one mute period can stay unmuted; `_waitForSilence` survives disable and enable;
`RestoreNow` with a pending recovery skips in-memory entries; unsaved edits are dropped on a profile switch; S9-S12.

### Release, licence and repository

| # | Defect |
|---|---|
| R1 | `THIRD-PARTY-NOTICES.txt` in the shipped packages has one line "Licensed under MIT" for Velopack and both Microsoft.Extensions packages instead of the licence text (`scripts/compliance.ps1:49`). Re-checked. Velopack's Rust crates are not audited. |
| R2 | SBOM `metadata.component.version` is `0.0.0` (`compliance.ps1:63`). Re-checked. |
| R3 | `tests/EvoMute.IntegrationTests/Data/silero-test.wav` (1.9 MB) has no documented source or licence. |
| R4 | `release.yml` uploads about 690 MB as one artifact; a private free repository has 500 MB and the quota was already hit. The release workflow has never completed. |
| R5 | The shipped Velopack installer has no automated test; `installer/EvoMute.iss` and `install-test.ps1` cover only the unshipped WinForms application. |
| R6 | Stale statements: "never run" in the three workflows and `RELEASE.md`; `STATE.md` on `publish.ps1`; `UPDATE_QUALIFICATION_REPORT.md` "no repository exists"; `PRIVACY.md` "no build has one yet"; `SECURITY.md` "Both installers"; `CLAUDE.md` "No network code". |

## Scores

| # | Area | Score | Evidence |
|---|---|---|---|
| 1 | Architecture | 8 | Core behind the interfaces of `Abstractions.cs`, one worker, adapters separate; two UIs and two hosts remain |
| 2 | Code quality | 8 | Build with analyzers and warnings as errors: 0 warnings; small commented units |
| 3 | Audio reliability | 7 | Journal is written before any change (`VolumeController.cs:276-280`), faults restore; D2 |
| 4 | Recovery | 6 | Atomic journal and watchdog; one attempt only (D2), closed applications linger (D6) |
| 5 | Concurrency | 8 | All coordinator members post to one queue; sessions also enumerated from the UI thread, no defect found |
| 6 | WPF implementation | 7 | View models behind interfaces, subscriptions released; stale-state bugs U2, U6 |
| 7 | UI/UX | 5 | Clear layout; D3, lost input, no busy or empty states |
| 8 | Design system | 5 | Thin token layer over WPF-UI, partly bypassed; spec components missing |
| 9 | Accessibility | 5 | Names and text contrast good; no announcements, focus loss, high contrast and screen reader not verified |
| 10 | Application manager | 7 | Deterministic rules, bulk actions; no packaged-app picker, delays or foreground rules; real audio not verified |
| 11 | Gaming functionality | 4 | D9; no real game or voice chat tried |
| 12 | Profiles | 7 | Switching, activation, import and export with tests; built-ins carry no settings |
| 13 | Configuration | 6 | Atomic, clamped, migrated; D7, D8 |
| 14 | Automatic updates | 3 | State machine and local-feed qualification; the shipped path cannot work (D1) |
| 15 | Update security | 4 | Hash, id and channel checks; no signature |
| 16 | Rollback | 5 | Passed one scripted crash on a local feed (not repeated here); S4-S8 |
| 17 | Installer | 5 | Velopack, per user, restore hooks; unsigned, not tested from Explorer or in CI |
| 18 | Portable release | 5 | Starts (run in this audit); no self-update, data in `%LOCALAPPDATA%` |
| 19 | Performance | 7 | 0.4 % idle CPU, 1.9 s start; working set 109 MB above target; real latency of 2.x not measured |
| 20 | Privacy | 8 | No telemetry, no audio on disk; stale `PRIVACY.md`, checks on by default, microphone open when minimized |
| 21 | Security | 5 | No admin rights, small surface; unsigned binaries and updates, runner and logs |
| 22 | Automated tests | 7 | 237 unit, 84 view model, 6 integration tests passed here; no UI automation or installer test in CI, coverage not judged |
| 23 | Documentation | 6 | Broad and mostly honest; stale statements (R6) |
| 24 | Open source licensing | 5 | MIT, audit, SBOM; R1, R3, right to publish still to be confirmed by the owner |
| 25 | GitHub repository | 4 | Private, sales and internal files tracked, no vulnerability reporting or protection |
| 26 | CI/CD | 5 | CI green on the runner, actions pinned, least privilege; release workflow never completed, runner risk |
| 27 | Release engineering | 4 | One version source, checksums verify; hand-published local build marked stable, R2 |
| 28 | Maintainability | 6 | Watchdog, single instance and state texts duplicated between the two applications; `ApplicationCoordinator` about 1000 lines |
| 29 | Future macOS readiness | 5 | Core targets `net11.0`, but the model assumes Windows sessions, process names and headset profiles |
| 30 | Production readiness | 4 | D1-D5 open, hardware validation not done |

## Definition of done (section 52)

| Items | Status |
|---|---|
| Branding, WPF, MVVM, themes, icons, application manager, rules, exclude, suspend, profiles, tray, shortcuts | PASS (implemented, simulated tests); behaviour on real audio PENDING MANUAL VALIDATION |
| Fluent design | FAIL (components missing, see `UI_UX_AUDIT.md`) |
| Gaming profiles, voice chat compatibility | FAIL (D9) |
| Audio recovery, watchdog | FAIL (D2) |
| Velopack, update center, progress, release notes, safe install, restart, rollback | PENDING MANUAL VALIDATION (local feed only, previous session) |
| GitHub Releases integration, automatic updates | FAIL (D1) |
| Configuration migration | PENDING MANUAL VALIDATION |
| Offline functionality | PASS (no network needed; by code) |
| MIT license, installer, portable, SHA256, automated tests, manual test plan, documentation, reviews and reports | PASS, with the defects above |
| SBOM | FAIL (R2) |
| Public repository readiness | FAIL |
| GitHub Issues, CI/CD | PASS for CI and templates; release workflow FAIL |

## Recommended order

1. Decide: will the repository be public? Without that, updates need another public feed.
2. Stop offering 2.2.0 as a stable release (mark it prerelease), if anyone besides the owner has access.
3. Fix D2, D3, D6, D7, then S4-S8 and U2-U6.
4. Before publication: runner, logs, `docs/sales/`, `STATE.md`, notices, WAV origin, right to publish, `CLAUDE.md` rule.
5. Sign, build the release in CI, then hardware validation (phase 14).
