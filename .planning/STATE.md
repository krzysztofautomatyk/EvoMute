# EvoMute 2.0 - project state (2026-12-22)

Specification: `.planning/SPEC.md` (local, not committed). Branch: `modernization/evomute-2`. Baseline tag: `v1.4.0-baseline`.

## Done

| Phase | Result | Evidence |
|---|---|---|
| 0 Git and baseline | repository created; 104 unit and 6 non-hardware integration tests passed before changes | commit "chore: baseline" |
| 1 Audio reliability | P0 stuck mute, P0 lost volume, P1 user re-mute, review findings 1-6 | 116 unit tests, tests seen failing first |
| 2 Rebrand and migration | EvoMute names, version 2.0.0-beta.1, data of VoiceMute taken over | 121 unit tests, build without warnings |
| ADR | `docs/adr/0001-wpf-user-interface.md` | - |

## Not verified

* Nothing was started after the rename: no run of the application, no hardware tests, no `scripts/publish.ps1`, no installer.
* Integration tests were last run before the rename.
* Migration from a real VoiceMute installation.
* Performance baseline of the WinForms application was not measured in this modernization.

## Known limits and open points

* After a crash in the middle of a fade, a mute the user sets before the restart is undone by recovery.
* The installer has a new AppId, so VoiceMute stays installed until the user removes it.
* The icon is still the VoiceMute artwork (phase 6).
* `LICENSE.txt` is not MIT yet (phase 10). Confirm the right to publish the code under MIT before publication.
* `docs/sales/` describes selling VoiceMute; decide whether it belongs in a public repository.
* The local Git identity is a placeholder; set the public identity before publication.

## Next: phase 3, WPF

1. Move composition, single instance, watchdog, autostart, logging and migration out of the WinForms project so that both
   applications use them.
2. New WPF project with MVVM (CommunityToolkit.Mvvm, WPF-UI), view models tested without a window.
3. Parity with `SettingsForm` and `TrayIconController`; keep WinForms until parity is shown.
4. Run it with `EVOMUTE_DATA_DIR` and `EVOMUTE_INSTANCE` set.

## Resume prompt

> Kontynuuj EvoMute 2.0. Przeczytaj `.planning/STATE.md` i `.planning/SPEC.md`. Jesteś na gałęzi `modernization/evomute-2`.
> Zacznij od uruchomienia testów i aplikacji po rebrandingu (z `EVOMUTE_DATA_DIR` i `EVOMUTE_INSTANCE`), potem wykonaj
> fazę 3 (WPF) zgodnie z sekcją "Next". Commituj po każdym etapie i nie publikuj niczego.
