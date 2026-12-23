# Release readiness, EvoMute 2.2.0

2026-12-23, commit `3b1685a`. Basis: `FINAL_AUDIT.md`. GO only where the area was verified.

| Decision | GO | Status | Reason | Needed for GO |
|---|---|---|---|---|
| Source Code | **NO** | FAIL | Builds without warnings, 327 tests pass, but audio can stay muted after a crash (D2) and Reset destroys profiles and rules (D3) | Fix D2 and D3; then D6, D7 |
| Repository (public) | **NO** | FAIL | Self-hosted runner, personal data in Actions logs, sales and internal files, incomplete notices, undocumented test recording, right to publish not confirmed | S2, S3, R1, R3, owner decisions, enable vulnerability reporting |
| Windows Package | **NO** | FAIL | Checksums verify and the portable build starts, but licence texts are missing from the shipped notices, SBOM version is wrong, files are unsigned; `Setup.exe` was not run in this audit | R1, R2, install and uninstall from Explorer, signing decision |
| Local Auto-Update | **NO** | PENDING MANUAL VALIDATION | Coordinator tests pass; the installed-package cycle is documented by an earlier session with 2.0.0 test builds and was not repeated | Repeat `scripts/try-update.ps1` with the release build; fix S4-S6 |
| GitHub Auto-Update | **NO** | FAIL | Private repository, no token: 404 (D1) | A feed the user can read without credentials, then a real update from one version to the next |
| Prerelease | **NO** | FAIL | Only people with repository access can download; updates fail for all; notices incomplete | D1 or updates switched off, R1, D2, D3 |
| Stable Release | **NO** | FAIL | All of the above, and no hardware validation | Every other row GO |
| Hardware Qualification | **NO** | PENDING MANUAL VALIDATION | No 2.x build muted a real output in a recorded test | `MANUAL_TEST_PLAN.md`, `TEST_PLAN.md` |

The GitHub release 2.2.0 is published as stable and "Latest" although this table gives Stable Release NO. Changing it is the
owner's decision; nothing on GitHub was changed by this audit.
