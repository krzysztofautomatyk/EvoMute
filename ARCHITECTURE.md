# Architecture

EvoMute is one per-user desktop process plus a small watchdog copy of the same executable.

```
microphone -> AudioCaptureService -> queue -> ApplicationCoordinator (worker thread)
                                               | SileroVoiceActivityDetector -> SpeechGate
                                               | EvoMuteStateMachine -> MuteCommand
                                               v
                                             VolumeController -> RecoveryJournal (disk)
                                               |
                                               v
                                             AudioSessionManager -> Windows Core Audio
```

| Project | Responsibility |
|---|---|
| `EvoMute.Core` | State machine, coordinator, volume controller, journal, settings. No Windows API, fully testable with fakes. |
| `EvoMute.Vad` | Silero VAD v6.3 on ONNX Runtime, model embedded in the assembly. |
| `EvoMute.Audio.Windows` | WASAPI capture, device enumeration and notifications, endpoint and session volume. |
| `EvoMute.App` | Tray, settings window, autostart, hotkey, single instance, watchdog, logging. |
| `EvoMute.Infrastructure` | Composition, single instance, watchdog and texts for the WPF application; links files of `EvoMute.App`. |
| `EvoMute.App.Wpf` | The WPF application that will replace `EvoMute.App`: views over view models that are tested without a window. |
| `tools/EvoMute.Bench` | Detector comparison and latency measurement. Not shipped. |

The specification's `RecoveryService` is `VolumeController.Recover` plus `RecoveryJournal`: undoing after a crash and undoing
after speech must follow the same rules, so they share one implementation.

## Threads

* **Capture thread** (highest priority) copies samples into the queue and does nothing else.
* **Worker thread** owns the state machine, detector and volume controller. Nothing else touches them, so there are no locks and
  no races between speech, tray commands and device events. It is the only writer of volume and of the journal.
* **UI thread** posts commands and reads an immutable status snapshot. It never waits, except up to 2 s while Windows suspends
  or ends the session and up to 5 s on exit, because audio must be restored before the process may stop.
* Core Audio callbacks only post to the queue.

If the worker falls behind by more than 200 messages, new audio is dropped instead of being processed late.

## State machine

Time is counted in processed audio (32 ms frames), not by a clock, so behaviour is deterministic.

| From | Event | To | Action |
|---|---|---|---|
| Disabled | enable | DeviceUnavailable, then Listening once the microphone is open | |
| Listening | voiced frame | SpeechDetected | |
| SpeechDetected | unvoiced frame | Listening | |
| SpeechDetected | voiced for `speechActivationMs` | Muted | mute |
| Muted | unvoiced frame | ReleasePending | |
| ReleasePending | voiced frame | Muted | restore is cancelled |
| ReleasePending | silent for `speechReleaseMs`, or 0.4 s after a sound shorter than 0.3 s | Restoring | start fade |
| Restoring | voiced frame | Muted | mute immediately |
| Restoring | fade finished | Listening | |
| any | no other application uses a microphone | Standby, microphone closed | restore now |
| Standby | another application opens a microphone, or the settings window opens | Listening | |
| any | microphone lost | DeviceUnavailable | restore now |
| any | failure | Error, retry after 3, 6, 12, then 30 s | restore now |
| any | disable | Disabled | restore now |

With `trigger` set to `HeadsetCallMode` the microphone stays closed and the detector idle. Every 200 ms the coordinator checks whether
another process records from a Bluetooth microphone and which profile the headset uses (D14). The change holds the mute (`Hold`). It is
released 0.4 s after the return to A2DP, but not before `speechReleaseMs` after the last use. "Restore audio" lasts until the next change.

While a program from `callApplications` records, neither trigger mutes, and an existing automatic mute ends. Manual and call mode
holds are separate, so ending one keeps the other.

"Mute now" holds the mute regardless of speech until "Restore audio". "Restore audio" during speech waits for a pause of `speechReleaseMs`
before speech can mute again.

## Muting and restoring

1. Read the current volume and mute flag of each target.
2. Write them to `recovery.json` (temporary file, flush to disk, atomic rename).
3. Change the system.
4. On restore, undo and remove the entry. The file is deleted when no entry is left.

With "Pause players while muted", `MediaPlayback` then pauses the playing sessions of the Windows media controls
(SMTC). Their ids are written to `paused.txt` first. Restore, start-up, `--restore` and the watchdog resume the ones
that are still paused; a list older than 10 minutes is dropped.

Rules that protect the user's own changes:

* An output or session that is already muted is not touched and not unmuted later.
* If the user unmutes during speech, EvoMute does not mute that target again until the next utterance.
* If the user changes the volume while muted or during a fade, the new volume stays.
* A volume is written back only if the current value is still the one EvoMute set.
* What cannot be undone (device unplugged, application closed) stays in the journal for up to 30 days and is undone when the
  device or application returns. It is retried every second. Windows remembers a session mute per application, so this case is real.

| Mode | Mechanism | Excluded applications | Fade |
|---|---|---|---|
| Complete silence | endpoint mute flag | not possible | yes |
| Selected applications | session mute flag; new sessions are caught by notification and every 500 ms | yes | no |
| Lower the volume | endpoint volume; 0 % uses the mute flag | not possible | yes |

With the output set to "default", the multimedia, console and communications defaults are all covered, because headsets often
expose a separate output for calls.

## Profiles

`Profiles.cs` in Core: the settings at the top level are those of the active profile (D17). `ProfileSelector` decides which
profile the running programs ask for; the coordinator raises `ProfileRequested` and the user interface applies it.

## Recovery layers

1. Normal exit, disable, suspend, log-off and handled exceptions restore directly.
2. The unhandled exception handler restores from the journal.
3. The watchdog (`EvoMute.Wpf.exe --watchdog <pid>`) waits on the main process handle and restores when it ends for any reason.
   It acts only on a journal written by that process.
4. The next start recovers what is left. `EvoMute.Wpf.exe --restore` does the same by hand.

Not covered: both processes killed together, power loss or a system crash. Audio then stays muted until EvoMute starts again or
the user unmutes in Windows.
