# EvoMute 3.0 - plan (GSD)

Goal: the interface of the design pack V2 on the existing engine, without losing a function. Branch `modernization/evomute-3`,
started from 4504f6b (2.5.0). No push, no release, no change of framework.

Design pack: `Downloads/EvoMute-3.0-Design-Pack-V2`. The folder without `-V2` has no `MASTER.webp` and no
`VISUAL-CONTRACT.md`, so V2 is the one that counts. Order of precedence: MASTER.webp, VISUAL-CONTRACT.md, mockups, SPECIFICATION.md.

## Baseline (measured 2026-12-25 before any change)

Release build 0 warnings; 289 unit, 110 WPF, 7 integration tests passed. Old screens: `.work/v3/before`.

## Decisions taken without asking

| # | Decision | Why |
|---|---|---|
| E1 | WPF and WPF-UI stay; own templates and palette on top | contract: no change of framework |
| E2 | The default accent is EvoMute violet; "as in Windows" is a choice (`system`) | MASTER shows violet; closes OD-02 |
| E3 | No built-in profile "AI dictation" and no sample rules | contract forbids them without consent (OD-03 stays open) |
| E4 | Rows that open a list show a down arrow, rows that open a page or details a right arrow | MASTER uses the down arrow for its list |
| E5 | The corners of the window are those of Windows, not 22 | a transparent window would lose snapping and speed |
| E6 | Tray icons take the tile and the colours of the pack but keep a different shape per state | colour must not be the only sign |
| E7 | Advanced options are an expander on their page; the pages are always in the side bar | the contract has six fixed entries |
| E8 | No "pause playback" policy per application | the engine has none; the spec forbids suggesting it |

## Phases

| Phase | Content | Needs | Done when |
|---|---|---|---|
| 1 Design system | palette (dark, light, high contrast), type, icons, logo, control templates, waveform | - | contrast test of every pair passes; no fixed colour in XAML |
| 2 Shell | header, side bar of 6, sub-pages of Settings, compact width, text scaling, dialogs | 1 | geometry test against the contract within 2 px |
| 3 Overview | hero with all states, cards, operating mode, actions | 2 | UI-01; the 6 states rendered in both themes |
| 4 Applications, Profiles | rows, selection, rule details; profile cards and details | 2 | UI-02, UI-03 |
| 5 Automation, Devices | both triggers, tuning, warnings, level | 2 | UI-04, UI-05 |
| 6 Settings and its pages | settings, shortcuts, diagnostics, updates, about | 2 | UI-06 to UI-10 |
| 7 Onboarding | scenario, devices, test, ready; skip and run again | 2-5 | UI-11 (the study with 10 people needs the owner) |
| 8 Quality | visual regression, DPI, accessibility, PL/EN, recovery, performance | 3-7 | gates below |
| 9 Audit and delivery | independent reviews, documents, Store assessment, report | 8 | no open critical or high finding |

## Gates

Build without warnings; format check; all unit, WPF and integration tests; hardware tests on this computer; crash test; visual
comparison with MASTER; captures of the running program in both themes and languages; publish and smoke test of the package.
A result is PASS, FAIL, BLOCKED or NOT RUN. Missing hardware is BLOCKED.

## Requirements

The matrix with evidence is in `docs/V3_REQUIREMENTS.md`, filled in during phase 8.
