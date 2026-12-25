# Security

## Reporting a vulnerability

Use **Security > Report a vulnerability** of this repository (GitHub private vulnerability reporting). Do not open a public issue
for a problem that is not fixed yet. If the button is missing, open an issue that only asks for a private channel, without details.

## Supported Versions

| Version | Supported |
|---|---|
| `3.1.x` | Yes |
| `3.0.x` | No |
| `< 3.0` | No |

Fixes go into the newest release.

## Design

* **Network for updates only.** No telemetry, accounts or keys. The only network code is in `src/EvoMute.Updates.Velopack`; a unit
  test fails if a network API appears elsewhere in `src/`. See [UPDATE_SECURITY.md](UPDATE_SECURITY.md) and [PRIVACY.md](PRIVACY.md).
* **Microphone data stays in RAM.** Samples live in short buffers and are discarded after detection. Nothing is written to disk
  and the microphone is never played back.
* **ONNX Runtime trace events.** Official Windows builds of ONNX Runtime can emit local ETW events. EvoMute turns them off with
  `DisableTelemetryEvents()` before the model is loaded.
* **What is stored** in `%LOCALAPPDATA%\EvoMute`: `settings.json`, `settings.before-update.json`, `settings.json.bad` (corrupt settings backup), `recovery.json` (only while audio is muted; contains device and session identifiers, which include application paths), `logs\evomute.log` (up to 2 MB plus four older files; start, stop, device names, programs that use the microphone, errors, and time, level, call-timing metadata and speech probability of every mute), `update.json`, `rollback`, `rollback.sha256` (integrity manifest for rollback packages), `icons`, `paused.txt`, `headsets.txt`, `restart.request`, `restart.last`, `languages`, and `migrated-from-voicemute`. Velopack also keeps `Velopack.log` in its installation folder. See [PRIVACY.md](PRIVACY.md) for retention details.
* **Diagnostic report.** Created only on request and never sent. The zip bundles `report.txt`, `settings.json`, `update.json`, and `evomute*.log`. User name, Windows domain, and computer name are replaced (including JSON-escaped and forward-slash profile paths), and device identifiers shortened. Device and application names stay, because they are needed to find a fault.
* **Microphone indicator.** The tray icon and Windows' own microphone indicator show when EvoMute is listening. "Disable" and
  the global shortcut close the microphone stream, not just the reaction to it.
* **Privileges.** Runs as the signed-in user (`asInvoker`, `uiAccess="false"`). The Velopack installer is per-user and never asks for elevation. The only registry value is
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\EvoMute`.
* **Local interface.** Named events in the user's session (`Local\EvoMute.*`) let a second start open the settings or ask the
  application to exit. Other programs of the same user can use them; they carry no data.

## Supply chain

* Package versions are pinned centrally. NuGet audit covers transitive packages, and any known vulnerability fails the build.
* `scripts/compliance.ps1` fails on a licence that is not on the allow list, and writes the CycloneDX SBOM and
  `THIRD-PARTY-NOTICES.txt`.
* The model comes from the `v6.3` tag of `snakers4/silero-vad` (MIT), SHA-256
  `59892301a48e373121ff29ef512598b4e5ff7ebba1a461e05d490fb3c21b354b`.

## Known limits

* Binaries are **not code-signed**, so SmartScreen may warn. Compare the download with `SHA256SUMS.txt`.
* EvoMute detects speech, not a particular speaker. Anyone near the microphone can trigger it.
