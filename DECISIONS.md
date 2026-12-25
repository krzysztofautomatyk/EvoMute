# Decisions

Versions and licences were checked on 2026-12-22 against nuget.org and the projects' own repositories.

## D1. Silero VAD v6.3 on ONNX Runtime

Measured with `EvoMute.Bench vad` on an i7-8700K: 40 synthetic Polish and English utterances and five kinds of non-speech.
Latency is from speech onset to the mute decision, in audio time, with 80 ms activation. "Early" means the detector was already
muted before speech began, so it reacted to the background.

| | RMS, adaptive | WebRTC, mode 3 | Silero, sensitivity 0.65 |
|---|---|---|---|
| Clean speech p50 / p95 | 84 / 96 ms | 94 / 116 ms | 94 / 138 ms |
| Quiet speech (-26 dB) p95 | 692 ms | 872 ms | 224 ms |
| White noise, 10 dB SNR | early 40/40 | p95 276 ms, early 1/40 | p95 224 ms |
| Low noise, 5 dB SNR | early 40/40 | missed 25/40 | p95 170 ms |
| Music under speech, 10 dB | early 40/40 | early 40/40 | p95 234 ms |
| False mutes per minute: keyboard | 0 | 1.0 | 0 |
| False mutes per minute: cough-like bursts | 30 | 30 | 0 |
| False mutes per minute: instrumental music | 9.6 | 13.2 | 0.5 |
| CPU per 32 ms frame | 1 us | 6 us | 107 us (0.34 % of one core) |
| Offline / commercial licence | yes / own code | yes / BSD (wrapper MIT) | yes / MIT (runtime MIT) |

RMS and WebRTC are faster on clean speech but react to nearly everything else. The cost of Silero is negligible.
Limits of this data: the voices are synthetic, coughs are approximated, and **music with vocals was not measured**. Vocals are
speech-like, so expect them to trigger detection when loudspeakers are audible in the microphone.

## D2. When speech counts (changed in 1.1.0)

Version 1.0.0 muted after two frames above 0.35. A user reported constant interruptions. Measurements with their Bluetooth headset,
numbers only and no sound stored:

* In a quiet minute, a faint noise at -48 dB reached 0.48 and 0.36 in two consecutive frames, enough to mute.
* In 10 minutes the old rule would have muted 23 times and a threshold of 0.5 alone 21 times. Most starts were clear speech
  (probability near 1, -25 to -39 dB), so no threshold can solve this: someone was talking without dictating.
* In 4 minutes with a check for leaking playback, nothing was playing. Two of three mutes were sounds shorter than 0.3 s.

Therefore:

| Rule | Reason |
|---|---|
| Listen only while another application uses a microphone (default, can be turned off) | removes mutes outside dictation |
| Threshold 0.5; frames below 0.7 count half; below -60 dB never | faint noise |
| After less than 0.3 s of sound, restore after 0.4 s instead of 1.2 s | breath, cough, bumps |

Speech onset to decision on clean synthetic speech: p95 116 ms (106 before). Quiet speech: 286 ms (192 before). No utterance was
missed. 40 utterances gave 40 mutes in four of five scenes and 44 when very quiet, so the short release rarely splits a sentence.
Lesson: synthetic negatives did not predict a real room.

## D3. Own Core Audio interop instead of NAudio

NAudio's current packages carry mismatched versions (`NAudio.Core` 3.4.0, `NAudio.Wasapi` 22.0.0). EvoMute needs about ten COM
interfaces, all stable since Windows 7. Declaring them removes a dependency and gives control over COM lifetimes. Windows itself
resamples to 16 kHz mono (`AUTOCONVERTPCM`).

## D4. Watchdog process: yes

Endpoint mute outlives the process that set it, so a crash would leave the computer silent. The watchdog is the same executable
waiting on a process handle: about 6 MB private memory and no measurable CPU. It covers a killed main process, which no in-process
handler can. It cannot cover a power loss.

## D5. Bluetooth microphones (revised in 1.4.0)

Opening a headset's microphone switches it from A2DP to the hands-free profile. EvoMute therefore opens the microphone only while
another program records, or not at all with the headset trigger (D14). Listening all the time is possible and comes with a warning.

## D6. No echo cancellation

With headphones the music does not reach the microphone. With loudspeakers it can. Removing it would need loopback capture and an
echo canceller, which is out of proportion for a tool specified for headphones.

## D7. One application list

The specification lists applications to mute and `excludedApplications`. Two lists can contradict each other, so mode B mutes every
session except the excluded ones, and the settings window shows it as check boxes. Exclusions cannot work in the endpoint-wide
modes and are hidden there.

## D8. No fade in application mode

Session volume is the user's mixer setting. Animating it for many sessions multiplies the values that can be wrong after a crash.

## D9. Self-contained folder, ReadyToRun, no Native AOT, no single file

WPF does not support trimming or Native AOT, and the code uses built-in COM interop, which AOT does not have.
A single file would unpack native libraries to the temporary folder at every start.

## D10. Velopack installer

Per-user installation without elevation, with updates and a portable zip from the same tool. The Inno Setup installer that came
first installed only the classic WinForms application and was removed with it.

## D11. Portable zip without portable settings

The zip runs without installation but uses the same `%LOCALAPPDATA%\EvoMute` folder. The recovery journal must be found by the
next start regardless of where the program was started from.

## D12. Languages are JSON files

A translator needs no developer tools, and a file added by the user survives updates. English fills gaps, and placeholders are
checked, so a bad file cannot crash the program. Resource assemblies would need a build for each language.

## D13. No fade on Bluetooth outputs

Headsets round the volume to coarse steps, possibly with a delay. A fade could then be mistaken for a change by the user and leave
the volume low.

## D14. The headset profile is read from the output meter

Windows has no documented call for the active profile. Measured on a Poly headset, Windows 11 22631, 50 ms sampling, by opening and
closing the headset microphone:

| Signal | At opening | After closing |
|---|---|---|
| Channel count of `IAudioMeterInformation` | 2 to 1 within 0.1 s | 1 to 2 after 5.1 s |
| Clock of a silent output stream | stops for 0.8 to 6 s | stops for 0.3 s after 5.1 s |
| Mix format, device period, endpoint properties, device events | unchanged | unchanged |

Two independent signals agree in time, so the channel count is used: it is a state, needs no stream and never opens the microphone. The
5.1 s were the same in five runs. The delay belongs to Windows or the headset and cannot be shortened by EvoMute.

Safeguards: an output counts as in call mode only after it has been stereo once, so a single earpiece is not muted forever. If the
headset stays in call mode 30 s after the last microphone use, audio returns anyway. Without a readable profile the open headset
microphone decides, as in 1.2.0. Headsets with LE Audio were not tested.

## D15. Calls are recognised by program name

Muting the output during a call silences the other person. Windows does not say whether a recording program holds a call or takes a
dictation, so a list of known call programs is used, and it can be edited. Limits: a call in a browser looks like dictation in a
browser. When a call starts with the headset trigger, audio can stop for about 0.6 s, because the profile changes before Windows
names the program. After a call, music stays silent until the headset is back in A2DP.

## D16. Application rules work per session

An output mute cannot spare one application. So as soon as a rule asks for something the output mute would not do, the mute
works on application sessions, also when that application is not running. Costs: no fade (sessions are restored at once), an
application that starts while you speak is heard until it is found, and a program whose process cannot be read stays audible.

Windows stores the level of a session per application, like its mute. The journal therefore keeps the original level until
the application is back, and a level you set yourself is never overwritten.

"Suspend" is not a rule about sound: while such a program runs, EvoMute stops as during sleep and changes no audio, also not
on "Mute now" or the test button; a manual mute ends when the program starts. Program names are read every 2 s, only when such a rule exists.

Conflicts between rules: higher priority, then a name over a pattern, then the longer pattern, then the policy that does less.
"Custom" lowers relative to the own level of the application. Delays and fades per rule and foreground-only rules are not
built.

## D17. The settings are always those of the active profile

A profile holds devices, detection, delays, volume, fade, automation and application rules. The top level of `settings.json`
holds the values of the active profile, the other profiles keep theirs in a list, and switching swaps them. So every screen
and both applications edit the active profile without knowing about profiles. A profile that was never used starts like
Default; no values are invented for "Gaming" or "Work".

Priorities: a running program assigned to a profile wins over the chosen profile, the profile listed first over others. A
choice you make while such a program runs holds until it ends. When it ends, the profile used before returns. Every start
begins with the default profile.

A switch goes through the normal settings change: audio is restored through the journal and muted again if speech goes on.
The coordinator only asks for a profile; the user interface thread writes the settings.

## D18. Pause and emergency restore are suspensions of the user

Both use the same suspension as a running "suspend" rule, so audio is restored through the journal and nothing listens.
Pause is not saved: a restart of EvoMute works again. Emergency restore pauses and restores, so that speech does not mute
again at once. A shortcut Windows refuses, or one given twice, is shown as such; the first action in the list keeps it.

## D19. Updates with Velopack

Package id `EvoMuteApp`, because the installer owns `%LOCALAPPDATA%\<id>` and removes it: the data folder `EvoMute` must not be
it. One feed per processor and channel (`win-x64-stable` and so on). Nothing is applied by Velopack on its own; an installation
starts only after automation is stopped, audio is restored and the journal is empty. No delta updates: the rebuilt package cannot
be verified against the release. The installed and one older package are kept as the way back; a new version that fails to get
healthy in two starts is replaced at the third. Network code lives only in `EvoMute.Updates.Velopack`; a test enforces it.

## D20. Pausing through the Windows media controls

The Play/Pause media key is a toggle: it starts music that was not playing. The media controls API reports what each
player does, so only a playing one is paused and only a paused one resumed. Price: the Windows SDK target framework
(10.0.17763) and its projection assemblies in the package. A player the user pauses again during the same mute cannot
be told apart and is resumed. The same holds for one paused by the user within two seconds after a restore: a player told to
play still reports "paused" for that long. A paused player that Windows no longer lists is dropped from `paused.txt`: it was
most likely closed, and an id kept for later would start music the user paused after opening it again.

## D21. The 3.0 look is a layer of our own on WPF-UI

The design pack V2 (MASTER.webp, then VISUAL-CONTRACT.md, then the mockups) decides. Colours come from one place, `Palette.cs`, as
`Evo.*` brushes, and a test holds every pair to WCAG AA, also for accents the user picks. `ApplicationThemeManager` of WPF-UI is not
used, because it replaces the background of open windows. Departures from the pictures, on purpose: the corners of the window are
those of Windows (a transparent window would lose snapping); tray icons differ in shape, not only in colour; one line below the level
says whether EvoMute listens; the sound card has "Mute now"; pages inside Settings have a way back.

## D22. No sample rules, no "AI dictation" profile

The contract forbids introducing sample data as defaults without the owner's consent. The mockups that show them are pictures.

## D23. What waits for a closed application does not hide the state

Such a change can wait for days. The status tells it apart (`WaitsForApplication`), the overview keeps its normal state and only the
sound card mentions it. Everything else that is not restored stays the first thing the window says.

## D24. A stuck audio call at exit ends the process

Releasing the services would wait for the same call for ever, the watchdog would wait for the process, and a new start would only ask
the old one for its window. So the process ends itself after five seconds and the watchdog restores.
