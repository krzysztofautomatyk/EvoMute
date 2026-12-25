# EvoMute 3.0 - project state (2026-12-25)

Plan: `.planning/v3/PLAN.md`. Branch `modernization/evomute-3`, nothing released. Version 3.0.0. Another session pushed `HEAD:main` from this checkout by mistake (2026-12-25 01:39), so `origin/main` holds the first two 3.0 commits (795230a, 18b6292) and 054fb59, an unfinished state whose CI failed; the later ones are local. The owner decides about main; do not rewrite it.

| Phase | State |
|---|---|
| 1 Design system, 2 Shell, 3 Overview, 4 Applications and profiles, 5 Automation and devices, 6 Settings pages, 7 First start | done |
| 8 Quality | done in software; hardware BLOCKED (no microphone, no Bluetooth) |
| 9 Audit and delivery | done: `docs/V3_AUDIT.md`, `V3_REQUIREMENTS.md`, `V3_VISUAL_REPORT.md`, `STORE_READINESS.md`, `TEST_REPORT.md` |

Next, all for the owner: what happens to `origin/main`; `MANUAL_TEST_PLAN.md` with a microphone and a headset; signing key; decide on a beta; OD-03 (profile "AI dictation").

Resume: read this, the plan and `docs/RELEASE_READINESS.md`; run the tests; do not push without consent.

---

# EvoMute 2.0 - project state (2026-12-23)

Specification: `.planning/SPEC.md` (local, not committed). Branch: `modernization/evomute-2`. Baseline tag: `v1.4.0-baseline`.

## Done

| Phase | Result | Evidence |
|---|---|---|
| 0 Git and baseline | repository created; 104 unit and 6 non-hardware integration tests passed before changes | commit "chore: baseline" |
| 1 Audio reliability | P0 stuck mute, P0 lost volume, P1 user re-mute, review findings 1-6 | 116 unit tests, tests seen failing first |
| 2 Rebrand and migration | EvoMute names, version 2.0.0-beta.1, data of VoiceMute taken over | 121 unit tests, build without warnings |
| ADR | `docs/adr/0001-wpf-user-interface.md` | - |
| Check after the rename | build, 121 unit and 6 integration tests, WinForms start and `--exit`, `scripts/publish.ps1` for x64 and arm64 | 2026-12-22 |
| 4 Application rules | `ApplicationRules`, per-session muting and lowering, suspend by running program, Applications screen | 162 unit, 34 view model and 6 integration tests; window captured |
| 4 review | six findings fixed: commands during suspension, inherited session levels, retries, unreadable sessions, the excluded list, late read-back | a test seen failing first for each |
| 5 Profiles | `Profiles.cs`, automatic activation, import and export, Profiles screen, tray menu | 189 unit, 40 view model and 6 integration tests; window captured |
| 6 Design, branding, accessibility, shortcuts | global shortcuts with conflict detection; themes and tokens; side bar; Overview; own logo, state and application icons; accessible names | 202 unit, 69 view model and 6 integration tests; all sections captured in both themes and languages |
| 7-8 Updates | `EvoMute.Updates`, `EvoMute.Updates.Velopack`, Updates screen, `scripts/pack-velopack.ps1`, health check and rollback | 237 unit, 74 view model and 6 integration tests; `docs/UPDATE_QUALIFICATION_REPORT.md` |
| 3 WPF, code | `src/EvoMute.App.Wpf`, `src/EvoMute.Infrastructure`; settings window and tray menu with view models | 21 view model tests, window captured in Polish and English |

## Not verified

* Application rules on real audio: session volume through `ISimpleAudioVolume`, recovery of a lowered session, the StarCraft
  and suspend scenarios of specification section 14, packaged applications, programs with several sessions.
* WPF, by hand: tray icon and menu, balloon notifications, global shortcut, dialogs opened from the tray, a second start
  opening the settings, a crash with the watchdog restoring, sleep, sign-out, user switching.
* WPF appearance: high contrast, the "like Windows" theme while Windows switches, scaling above 100 %, several monitors,
  keyboard only by hand, a screen reader (names were read through UI Automation only). No claim of accessibility compliance.
* Shortcuts pressed on real keys, the pause and profile entries of the tray menu, the new state icons seen in the real
  notification area, choosing an own application icon in the real dialog, icons of elevated programs (expected: letter).
* The WinForms window with the new icons was not looked at; the installers were not rebuilt with the new icon.
* CPU with automation enabled (it would listen and could mute the user's audio).
* WPF muting of real audio (it was started and listened; nothing was muted).
* Hardware tests, the installers and portable zips that `publish.ps1` built, migration from a real VoiceMute installation.
* Performance of the WinForms application was not measured. WPF with automation disabled, after 30 s: tray only
  141-281 ms of CPU per 20 s (0.7-1.4 % of one core), Overview open 484 ms per 20 s (2.4 %); private memory 40 and 92 MB.

* Profiles with real programs and devices, the tray profile menu by hand, a switch during real muting, the WinForms window
  following a switch.

## Known limits and open points

* **Needs the user:** `CLAUDE.md` still says "No network code". The specification requires updates, so the rule should read:
  "Network code only in `src/EvoMute.Updates.Velopack` (updates); no audio on disk, no microphone playback." Not edited.
* No release address is built in (`-p:EvoMuteUpdateRepository=...`); GitHub Releases are untested.
* `publish.ps1`, `compliance.ps1`, the SBOM and the licence notices do not cover the WPF application or Velopack.
* Packages are unsigned. No deltas (about 90 MB per update). `EvoMute.Wpf.exe` keeps its name for now.
* An Inno-installed EvoMute (there is one in `%LOCALAPPDATA%\Programs\EvoMute`) should be removed before the Velopack one.

* Specification sections 16 to 21 are not complete: no sorting, filtering, multiple selection or group operations of
  applications, no detail panel, no snackbar or skeleton, only the sections that have a function (no Updates).
* The WinForms window edits only the on/off shortcut; the others work there but are edited in WPF or `settings.json`.
* Profiles have the restore fade only; there is no fade-in in the application. The WinForms application switches profiles
  automatically and at start but has no menu or screen for them.
* A settings change still waiting to be saved (under a second) is dropped if the profile switches at that moment.

* Not built from sections 12 and 13: delays and fades per rule, foreground-only rules, child
  processes, packaged application picker. A full path is reduced to the program name.
* With a rule that needs sessions there is no fade, and a program started while speaking is heard until it is found.
* The WinForms window shows only excluded applications; other rules are edited in WPF or `settings.json`.
* The WPF application is not published, installed or listed in the SBOM; `scripts/publish.ps1` and `compliance.ps1` cover
  the WinForms project only. Its assembly is `EvoMute.Wpf` until it replaces `EvoMute.exe`.
* Until the WinForms project is removed, single instance and watchdog exist twice (`Program.cs`, `Infrastructure/AppHost.cs`),
  as do the state texts and icons (`TrayIconController.cs`, `Infrastructure/StatusPresentation.cs`). Change both.
* `Infrastructure` links `Strings.cs`, `SystemIntegration.cs`, `DiagnosticReport.cs` and `Languages/` from
  `src/EvoMute.App`. Moving them there for good was blocked by the permission mode of the session; do it when WinForms goes.
* After a crash in the middle of a fade, a mute the user sets before the restart is undone by recovery.
* The installer has a new AppId, so VoiceMute stays installed until the user removes it.
* `assets/logo` and `EvoMute.ico` are drawn by `scripts/make-icons.ps1`; change the script, not the files.
* `LICENSE.txt` is not MIT yet (phase 10). Confirm the right to publish the code under MIT before publication.
* `docs/sales/` describes selling VoiceMute; decide whether it belongs in a public repository.
* The local Git identity is a placeholder; set the public identity before publication.

## Next

1. Verify the WPF application by hand (list above); then it can replace WinForms: move the linked files, rename the assembly
   to `EvoMute`, point `publish.ps1`, `compliance.ps1` and the installer at it, delete `src/EvoMute.App`.
2. Try the rules with real programs.
3. The next phase of the specification.

## Resume prompt

> Kontynuuj EvoMute 2.0. Przeczytaj `.planning/STATE.md` i `.planning/SPEC.md`. Jesteś na gałęzi `modernization/evomute-2`.
> Zacznij od sekcji "Next". Commituj po każdym etapie i nie publikuj niczego.

## Phases 9-11, interrupted by a usage limit (2026-12-23)

Done: release scripts, lock files and workflows (never run), Applications screen for section 19, `scripts/bench-app.ps1`, MIT
`LICENSE`, public documents, issue and PR templates. 237 unit and 81 view model tests passed; integration tests not rerun.

Measured (x64, automation off): start to window median 1.9 s WinForms, 2.5 s WPF (both ReadyToRun; the packed WPF build is
not ReadyToRun); private memory 30 MB WinForms, 42 MB WPF, watchdog 7 MB; working set 81 and 110 MB (WPF above the 100 MB
target); idle CPU in 60 s about 0.6-0.7 s of one core; Setup 95 MB x64 and 87 MB ARM64, package 87 and 81 MB, no deltas.

Open:
* WinForms stays: parity is not proven without hardware validation of the WPF application.
* User decisions before publication: `docs/sales/`, right to publish under MIT, `CLAUDE.md` network rule.
* `artifacts/release` now holds the WPF build; the earlier WinForms packages there were replaced.

## Phase 12 - independent final audit (2026-12-23, commit 3b1685a)

Done. No code changed, nothing pushed. Documents: `docs/FINAL_AUDIT.md`, `RELEASE_READINESS.md`, `SECURITY_AUDIT.md`,
`PERFORMANCE_REPORT.md`, `UI_UX_AUDIT.md`, `TEST_REPORT.md`. Own run: build clean, 237 unit, 84 view model, 6 integration tests.

All eight GO decisions are NO (source, repository, package, local update, GitHub update, prerelease, stable, hardware).

Earlier sections of this file are partly out of date: GitHub now has a private repository, a published release 2.2.0 (built
locally; the Release run was cancelled) and the update address is built into it; `publish.ps1` covers the WPF application.

Open, in order:
1. Owner decisions: public repository or another feed; 2.2.0 as prerelease; `docs/sales/`; right to publish; `CLAUDE.md` rule.
2. Code: D2 (stuck mute after crash), D3 (Reset), D6, D7, S4-S8, U2-U6.
3. Before publication: unregister the self-hosted runner, delete old Actions runs, notices, SBOM version, WAV origin.
4. Signing, release built by CI, hardware validation.

## Audit fixes (2026-12-23, after phase 12)

Fixed locally, each in its own commit; not pushed and not in any published package (2.2.0 does not contain them):
D2, D3, D6, D7, D8, S4-S8, S9 (downloaded package only), S10, S12, U2-U6, R1, R2, R6 (except `CLAUDE.md`), microphone open
while minimized, a second recovery bug (muting over an unread journal). A review of the recovery changes found that a
waiting watchdog could act on stale entries; fixed.

Run here: build without warnings, 252 unit, 100 view model, 6 integration tests. NOT VERIFIED: the watchdog retry with real
processes, the rollback of a crashing version in an installed build, screen reader announcements, anything on real audio.

Open: D4 (signing, see `UPDATE_SECURITY.md`), D5 (old Actions logs), D9 (decision: Discord as a default call program), D12,
S11, two low audio items, medium and low UI items, R3 (origin of the test WAV), R4, R5, `CLAUDE.md` "No network code".
`dotnet format` reports line endings in test files (seen earlier in `UpdatesViewModelTests.cs`).
