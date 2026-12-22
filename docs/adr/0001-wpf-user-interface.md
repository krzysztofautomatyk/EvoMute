# ADR 0001: WPF for the EvoMute user interface

Status: accepted, 2026-12-22. Implemented next to the WinForms application, which is still the one that is shipped.

## Context

VoiceMute 1.4.0 has a WinForms tray application on .NET 11. EvoMute 2.0 needs navigation, per-application rules, profiles,
an update centre, themes and accessibility, without paid controls and without rewriting the audio engine.

## Options

| | WPF | WinUI 3 | Avalonia |
|---|---|---|---|
| Ships with the .NET desktop runtime | yes | no, needs the Windows App SDK | no |
| Tray application | `Wpf.Ui.Tray` or WinForms `NotifyIcon` | no built-in tray icon | built-in `TrayIcon` |
| COM interop and existing code | unchanged | unchanged | unchanged |
| macOS later | no | no | yes |

This table is a comparison of documented features. None of the three was benchmarked for this decision.

## Decision

WPF with MVVM.

| Package | Version checked on 2026-12-22 | Licence |
|---|---|---|
| WPF-UI, WPF-UI.Tray | 4.3.0 (targets up to `net10.0-windows`, usable from `net11.0-windows`) | MIT |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| Velopack (updates) | 1.2.161 | MIT |

WPF-UI 4.3.0 and CommunityToolkit.Mvvm 8.4.2 build and run on .NET 11. `WPF-UI.Tray` is not used: the tray is a WinForms
`NotifyIcon`, because a notification that restores the audio when clicked is required. Velopack is not referenced yet.

## Consequences

* The WinForms application stays until the WPF application has the same functions.
* macOS support would need another user interface. Core, detector, rules and profiles stay free of Windows and WPF types,
  so only the adapters and the interface would be replaced.
* If WPF-UI fails on .NET 11, the fallback is the Fluent theme built into WPF.
