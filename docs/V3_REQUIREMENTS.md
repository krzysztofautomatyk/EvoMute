# EvoMute 3.0: requirements and evidence

2026-12-25. Source: design pack V2 (`VISUAL-CONTRACT.md`, `SPECIFICATION.md`). PASS needs a test or a measurement; BLOCKED means the
hardware or a person was missing. Test classes are in `tests/EvoMute.Wpf.Tests` unless another project is named.

## Visual contract

| Requirement | Status | Evidence |
|---|---|---|
| Measures of the canvas, side bar, cards, buttons | PASS | `ContractTests.The_overview_has_the_measures_of_the_approved_picture`, within 2 units; pixel measures in `V3_VISUAL_REPORT.md` |
| Six entries; shortcuts, diagnostics, updates, about from Settings | PASS | `HeroTests.Pages_inside_settings_keep_it_selected_and_lead_back` |
| Colours of `tokens.json`, dark and light | PASS | `Views/Palette.cs`; contrast in `PaletteTests` |
| Flat wave unless something is measured | PASS | `ContractTests.Nothing_measured_means_no_picture_of_a_signal` |
| Switch means on or off, pause is temporary | PASS | `HeroTests.Off_and_paused_are_not_the_same` |
| Every existing function kept | PASS | independent comparison of all old and new bindings (`V3_AUDIT.md`) |
| No sample data as defaults | PASS | no new profile or rule; D22 |
| Comparison at the same size and scale; 100 to 200 % | PASS | `ContractTests.Every_page_fits_at_every_scale` draws at 100, 125, 150 and 200 %; a display really set to another scale: NOT RUN |

## Screens

| Screen | Status | Evidence, limits |
|---|---|---|
| UI-01 Overview | PASS | 6 states in 2 themes as approved pictures; every status combination has words (`HeroTests`); real output state read from Windows |
| UI-02 Applications | PASS | `ApplicationsViewModelTests`; search, filter, sort, several at once, confirmation, empty state |
| UI-03 Profiles | PASS | `ProfilesViewModelTests`; selected and active differ also in contrast themes; import checked before saving |
| UI-04 Devices | PASS in software, BLOCKED for hardware | missing microphone, missing output and denied access have words of their own; unplugging real devices not tried |
| UI-05 Automation | PASS | controls depend on the trigger (`SettingsViewModelTests`); a change of the trigger restores (`CoordinatorTests`) |
| UI-06 Shortcuts | PASS | conflicts, removal, reset; real keys: BLOCKED in this session, `scripts/shortcut-test.ps1` |
| UI-07 Diagnostics | PARTLY | cause, time, result, filter, honest texts. The history has mutes only: no errors and no correlation id, because the engine reports none |
| UI-08 Settings | PASS | saved at once and kept (`SettingsViewModelTests`); no cut text in either language |
| UI-09 Updates | PASS for the interface | states told apart; damaged and unsigned packages refused (`UpdateTests`, `VelopackFeedTests`); update of an installed 3.0: NOT RUN |
| UI-10 About | PASS | links come from the build; no network code (`Only_the_update_adapter_contains_network_code`) |
| UI-11 First start | PASS, study BLOCKED | four steps, skip, run again; a test counts only when the sound came back. The study with 10 people needs the owner |

## Safety of the audio

| Requirement | Status | Evidence |
|---|---|---|
| SAFE-01 only own changes undone, the user's changes win | PASS | `VolumeControllerTests`, `RuleVolumeTests`; hardware tests on the real output |
| SAFE-02 no player started that was not paused by EvoMute | PASS | `MediaPlaybackTests` |
| SAFE-03 devices, profiles, crash, leaving | PASS | `CoordinatorTests`; `scripts/crash-test.ps1` 12 of 12; `scripts/ui-audio-test.ps1` 9 of 9 through the real buttons |
| SAFE-04 emergency restore and documented recovery | PASS | shortcut action in `ShortcutTests`; `RECOVERY_GUIDE.md` |
| SAFE-05 calls | PASS in software, BLOCKED for real calls | `CoordinatorTests` |

## Accessibility and language

| Requirement | Status | Evidence |
|---|---|---|
| Contrast 4.5:1 text, 3:1 marks, also for 8 accents | PASS | `PaletteTests` |
| Names for everything that takes the focus | PASS | `ContractTests.Screen_readers_find_a_name_for_everything_that_takes_the_focus` |
| Focus visible, follows into pages and back | PASS | templates; `The_focus_follows_into_a_page_of_settings_and_back` |
| Contrast themes | PASS for the colours | `A_contrast_theme_uses_only_its_own_colours`; Windows itself switched to one: NOT RUN |
| Polish and English complete, same values, no cut text | PASS | `AccessibilityTests`, `No_label_of_the_side_bar_or_a_button_is_cut` |
| Reduced motion | PASS | `ContractTests.Without_animations_the_level_stands_still_in_the_middle` |
| Text size of Windows | implemented, NOT RUN with the setting changed | `TextScale` |
| Narrator used by a person | NOT RUN | - |
