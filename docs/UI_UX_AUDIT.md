# UI, UX and accessibility audit, EvoMute 2.2.0 (WPF)

2026-12-23, commit `3b1685a`. Static review of XAML, code-behind and view models, plus the three screenshots in
`assets/screenshots`. The window was not operated: findings are traced in code, not reproduced. High contrast, screen reader,
scaling above 100 % and keyboard use by hand: PENDING MANUAL VALIDATION.

## Status after fixes (2026-12-23)

Fixed in the source: U1-U6 (U5 is checked only statically: no screen reader was used), and the microphone staying open while
minimized. The medium and low findings below are otherwise open. The window was not operated: PENDING MANUAL VALIDATION.

## Verdict: FAIL

Paths are under `src/EvoMute.App.Wpf`.

## High

| # | Finding and sequence | Where |
|---|---|---|
| U1 | **Reset deletes all own profiles and application rules.** Create a profile and rules, Settings, Reset, OK. The question only says "Reset all settings to their defaults?". No backup, no undo. (re-checked) | `ViewModels/SettingsViewModel.cs:409-419` |
| U2 | Shortcut editor loses keyboard focus after each change: the list is replaced, all text boxes are rebuilt. | `SettingsViewModel.cs:131-136,354-358`, `Views/Pages/ShortcutsPage.xaml:9-19` |
| U3 | Shortcut capture accepts Alt+F4, Ctrl+C and the like as global hotkeys, without warning. | `ShortcutsPage.xaml.cs:24-56`, `src/EvoMute.App/SystemIntegration.cs:85-97` |
| U4 | Typed values are lost on close: fields update on lost focus and Esc closes the window from any text box. | `ProfilesPage.xaml:17`, `ApplicationsPage.xaml:93`, `MainWindow.xaml:12` |
| U5 | Live regions never announce: `LiveSetting` is set but `LiveRegionChanged` is never raised (re-checked: no occurrence). | `MainWindow.xaml:30,37`, `UpdatesPage.xaml:9` |
| U6 | The call-programs box keeps the old profile's text after a profile switch; the next keystroke writes it into the new profile. | `SettingsViewModel.cs:241-253,474-486` |

## Medium

* Language change leaves parts of the open window in the old language (Profiles rows, Applications filters and status, Updates
  choices).
* The only "Advanced" switch is on Settings but reveals controls on Automation and Audio; it is not persisted.
* The microphone stays open while the window is minimized (`KeepListening`, `SettingsViewModel.cs:66,448`).
* At minimum size or high scaling the bottom of Profiles and Applications can clip (by arithmetic, not seen).
* "Reset to default" on a selection and per-row Remove delete rules without confirmation or undo.
* No empty, loading or busy states; a failed command is only logged (`Program.cs:47-51`); empty names fail silently.
* Tray menu lacks Check for updates, Install pending update, GitHub and Report an issue.

## Low

Update balloon uses the warning icon and opens Overview, not Updates; no tooltips; reduced motion ignored; About has no
repository or licence links; release notes shown as raw Markdown; native message boxes are not themed.

## Contrast (computed from the theme tokens)

Text pairs pass AA in both themes (lowest: caution on light 5.03:1). Accent presets against the light background 4.34-5.14, dark
3.04-3.60. Orange status glyph on light 2.73:1 (shape also differs). High contrast values: not resolved.

## Specification coverage

| Sections | State |
|---|---|
| 16 design system | dictionaries, three themes, accent presets, cards present; tooltips, snackbar, own dialogs, empty/error states, reduced motion missing; some tokens bypassed by literals |
| 17-18 window, overview | all sections and live values present; no notifications area |
| 19 application manager | search, sort, filter, bulk actions, rules present; no packaged-app picker, no delays, fades or foreground rules |
| 20-21 icons, tray | own logo and state icons; menu items above missing |
| 22 shortcuts | all six actions and conflict detection; U2, U3 |
| 24-25 updates | five modes, progress, cancel, rollback, history; no Restarting or Completed state |
| 48 localization | 260 keys in both languages, none missing; live switch incomplete; units are literals |
| 49 accessibility | accessible names and visible focus; U2, U5; no claim of compliance is possible |

## Fix first

U1, U6, U4, U2, U3, U5.
