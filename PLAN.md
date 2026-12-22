# Plan

| Phase | State | Result |
|---|---|---|
| 0 Research | done | Versions, licences and formats checked; DECISIONS.md |
| 1 Audio proof of concept | done | Interop, capture, detector comparison, real mute and restore |
| 2 Application core | done | State machine, coordinator, volume controller, journal, settings |
| 3 Tray and UI | done | Tray, settings window, autostart, shortcut, PL and EN |
| 4 Quality and security | done, except items below | Unit, integration, crash and latency tests; audits |
| 5 Packaging | done | x64 and ARM64 installers, portable zips, SBOM, notices, checksums, CI workflow |
| 6 Acceptance | done, except items below | REQUIREMENTS.md, docs/TEST_REPORT.md |
| 7 False mutes, logs, languages, sales texts (1.1.0) | done | CHANGELOG.md, docs/sales |

## Open

1. Manual scenarios in TEST_PLAN.md: dictation with music, headset off and on, sleep, sign-in.
2. The 24-hour endurance run.
3. First run of the CI workflow, once the project is in a GitHub repository.
4. ARM64 and Windows 10 machines.
5. The user's verdict on the interruptions with 1.1.0 during real dictation.
6. Owner decisions (docs/sales/LAUNCH.md): distribution licence (LICENSE.txt), code signing certificate, Inno Setup licence for commercial use.
