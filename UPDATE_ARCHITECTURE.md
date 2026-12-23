# Update architecture

Decisions: D19 in [DECISIONS.md](DECISIONS.md). Measured behaviour: [docs/UPDATE_QUALIFICATION_REPORT.md](docs/UPDATE_QUALIFICATION_REPORT.md).

| Part | Where |
|---|---|
| Versions, policies, state, health check | `src/EvoMute.Updates` (no network, no Velopack) |
| Velopack and GitHub | `src/EvoMute.Updates.Velopack` (the only network code) |
| Screen, notification, installer hooks | `src/EvoMute.App.Wpf` (`Updating.cs`, `UpdatesViewModel.cs`) |

## Flow

check → (skip, remind later) → download → verify SHA-256 → stop automation and confirm restored audio → record what is pending →
install after exit → restart → the new version confirms that it is healthy.

If audio cannot be restored, nothing is installed. Policies: turned off, only on request, notify (default), download, install
when idle. Checks run at start and every six hours, with back-off after failures.

## Rollback

The installed package is kept before a download. A new version that fails to get healthy in two starts is replaced by it at the
third start, once. The user can also go back from the Updates screen; that version is then not offered again. A version that
fails before `Main` reaches the check cannot be repaired this way.

## Files

| Location | Content | Removed by uninstall |
|---|---|---|
| `%LOCALAPPDATA%\EvoMuteApp` | program, `Update.exe`, downloaded package | yes |
| `%LOCALAPPDATA%\EvoMute` | settings, profiles, rules, icons, logs, journal, `update.json`, up to two packages for rollback | **no** |

No delta packages: an update downloads about 90 MB. The portable zip does not update itself.
