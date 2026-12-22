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
| 3 WPF, code | `src/EvoMute.App.Wpf`, `src/EvoMute.Infrastructure`; settings window and tray menu with view models | 21 view model tests, window captured in Polish and English |

## Not verified

* Application rules on real audio: session volume through `ISimpleAudioVolume`, recovery of a lowered session, the StarCraft
  and suspend scenarios of specification section 14, packaged applications, programs with several sessions.
* WPF, by hand: tray icon and menu, balloon notifications, global shortcut, dialogs opened from the tray, a second start
  opening the settings, a crash with the watchdog restoring, sleep, sign-out, user switching.
* WPF appearance: light theme, high contrast, scaling above 100 %, several monitors, keyboard only, screen reader.
* WPF muting of real audio (it was started and listened; nothing was muted).
* Hardware tests, the installers and portable zips that `publish.ps1` built, migration from a real VoiceMute installation.
* Performance of neither application was measured in this modernization.

* Profiles with real programs and devices, the tray profile menu by hand, a switch during real muting, the WinForms window
  following a switch.

## Known limits and open points

* Keyboard shortcuts of specification section 22 (pause, emergency restore, next and previous profile, open) are not built.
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
* The icon is still the VoiceMute artwork (phase 6).
* `LICENSE.txt` is not MIT yet (phase 10). Confirm the right to publish the code under MIT before publication.
* `docs/sales/` describes selling VoiceMute; decide whether it belongs in a public repository.
* The local Git identity is a placeholder; set the public identity before publication.

## Next

1. Verify the WPF application by hand (list above); then it can replace WinForms: move the linked files, rename the assembly
   to `EvoMute`, point `publish.ps1`, `compliance.ps1` and the installer at it, delete `src/EvoMute.App`.
2. Try the rules with real programs.
3. Keyboard shortcuts (section 22), then the next phase of the specification (design system, sections 16 to 21).

## Resume prompt

> Kontynuuj EvoMute 2.0. Przeczytaj `.planning/STATE.md` i `.planning/SPEC.md`. Jesteś na gałęzi `modernization/evomute-2`.
> Zacznij od sekcji "Next". Commituj po każdym etapie i nie publikuj niczego.
