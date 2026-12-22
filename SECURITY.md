# Security and privacy

* **Offline.** The application contains no network code, no telemetry, no accounts and no keys. A unit test fails if a network API
  appears in `src/`.
* **Microphone data stays in RAM.** Samples live in short buffers and are discarded after detection. Nothing is written to disk
  and the microphone is never played back.
* **ONNX Runtime trace events.** Official Windows builds of ONNX Runtime can emit local ETW events. VoiceMute turns them off with
  `DisableTelemetryEvents()` before the model is loaded.
* **What is stored** in `%LOCALAPPDATA%\VoiceMute`: `settings.json`, `recovery.json` (only while audio is muted; contains device
  and session identifiers, which include application paths) and `logs\voicemute.log` (up to 2 MB plus four older files; start, stop,
  device names, programs that use the microphone, errors, and time, level and speech probability of every mute).
* **Diagnostic report.** Created only on request and never sent. User name, computer name and profile paths are replaced, and device
  identifiers shortened. Device and application names stay, because they are needed to find a fault.
* **Microphone indicator.** The tray icon and Windows' own microphone indicator show when VoiceMute is listening. "Disable" and
  the global shortcut close the microphone stream, not just the reaction to it.
* **Privileges.** Runs as the signed-in user. The installer is per-user and never asks for elevation. The only registry value is
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\VoiceMute`.
* **Local interface.** Named events in the user's session (`Local\VoiceMute.*`) let a second start open the settings or ask the
  application to exit. Other programs of the same user can use them; they carry no data.

## Supply chain

* Package versions are pinned centrally. NuGet audit covers transitive packages, and any known vulnerability fails the build.
* `scripts/compliance.ps1` fails on a licence that is not on the allow list, and writes the CycloneDX SBOM and
  `THIRD-PARTY-NOTICES.txt`.
* The model comes from the `v6.3` tag of `snakers4/silero-vad` (MIT), SHA-256
  `59892301a48e373121ff29ef512598b4e5ff7ebba1a461e05d490fb3c21b354b`.

## Known limits

* Binaries are **not code-signed**, so SmartScreen may warn. Compare the download with `SHA256SUMS.txt`.
* VoiceMute detects speech, not a particular speaker. Anyone near the microphone can trigger it.
