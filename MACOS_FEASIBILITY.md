# macOS feasibility and plan

Researched on 2027-01-01. macOS is **not** supported, and **nothing here was run on a Mac**. Each statement is marked:

* **[C]** checked in this repository or its packages
* **[D]** documented by Apple, Microsoft or the project concerned
* **[R]** reported by others, often one project on one computer
* **[T]** unknown until tested on a real Mac

## Verdict

Feasible without an audio driver, as a smaller product than on Windows. Keep the .NET engine, write a new interface and a new audio
layer. Two things come before any interface work: a reason for the product (next section) and four experiments on a real Mac.

| Question | Choice |
|---|---|
| Engine | The existing .NET Core, Vad and Updates projects |
| Interface | Avalonia, on macOS only. WPF stays on Windows. |
| Audio | A small native library (C or Objective-C, flat C interface) in the same process |
| Systems | Apple silicon, macOS 15 or later |
| Distribution | Developer ID, notarization, Velopack `.pkg`, outside the Mac App Store |
| First release | Mutes or lowers the whole output; no rules per application |

Why these limits: .NET 11 supports macOS 15, 26 and 27 [D]. ONNX Runtime 1.32.0 contains `osx-arm64` but no `osx-x64` [C], and
macOS 27 does not run on Intel [R].

## Who needs it on macOS

Dictation programs there already quieten other sound themselves:
[superwhisper](https://superwhisper.com/docs/get-started/settings-sound) pauses by default and can mute or lower,
[VoiceInk](https://tryvoiceink.com/docs/recording-feedback) mutes by default, and
[Wispr Flow](https://docs.wisprflow.ai/articles/7231650589-auto-mute-music-while-dictating-on-macos-how-audio-detection-works) offers it
as an option [D]. A short search found no general program that mutes the output on detected speech.

What may remain: dictation in a browser, programs without this function, people who use several of them, and Apple Dictation, unless it
lowers sound itself [T]. **If no real users can be named for whom the built-in functions are not enough, stop here.**

## Features compared with Windows

| Feature | macOS | Mechanism and limits |
|---|---|---|
| Mute the output | yes | Device mute, else volume 0. HDMI and DisplayPort offer neither [R]; they need a process tap. |
| Lower the output, fade | yes | Only where the device has a volume control. No fade on Bluetooth, as in D13. |
| Listen only while another program records | probably | Process objects report who records, with process id [D]. Changes are not notified [R], so they are polled. |
| The same with Apple Dictation | uncertain | It records through `corespeechd`, which also records briefly at other times [R]. Only an undocumented notification tells them apart. |
| Mute selected applications | later | A process tap that is read and discarded silences a process [R]. Needs the "System Audio Recording" permission. |
| Lower selected applications | no | The sound would have to be processed and played again: latency and drop-outs. |
| Headset call mode trigger | later | The output sample rate falls below 32 kHz in call mode [R]. Return time is unknown [T]. |
| Pause players | later | The state of players is closed to ordinary programs since 15.4 [R]. What remains is a private interface or AppleScript. |
| Recovery after a crash | yes, to be proven | Journal and watchdog stay. Treat a device mute as outliving the process [T]. |

The orange microphone indicator of macOS shows whenever EvoMute listens. That is one more reason for listening only while another program
records (D2).

## Why not another approach

| Approach | Reason against |
|---|---|
| Swift rewrite | Best interface, but discards the tested rules that keep audio from staying muted, and doubles every later change. |
| Avalonia on both systems | Rewrites the finished 3.x interface without a gain for Windows users. Possible later. |
| .NET for macOS with AppKit | Better menu and VoiceOver, same engine. Needs a Mac for all interface work. **This is the fallback.** |
| .NET helper with a SwiftUI front end | Two processes, two languages, a protocol, and unclear ownership of the microphone permission. |

Strongest argument against Avalonia: a menu and one small window do not need its renderer, and an open bug leaks controls read by
accessibility clients ([22902](https://github.com/AvaloniaUI/Avalonia/issues/22902)). The view models must therefore not depend on
Avalonia. Change to AppKit if the leak shows in our window, if idle memory is clearly above 100 MB, or if development moves to a Mac.

## Stage 0: decisions and equipment (owner)

1. Name the users (see above), for example with a question in the repository or to existing users.
2. Mac: **available**, with Apple silicon. Its macOS version must be 15 or later. Still needed for E5: a Bluetooth headset.
   Velopack cannot pack for macOS on Windows [D], so releases are built there too.
3. Apple Developer Program, 99 USD a year [D]. An individual account shows the **owner's legal name** to users; an organisation needs
   a legal entity and a D-U-N-S number. Not needed for the experiments, except for the permission test.
4. Later: two certificates (Application, Installer) and a notarization key, kept in a keychain on the Mac, never in GitHub.

## Stage 1: experiments

Throw-away code without an interface, as a signed `.app` on a clean account and not started from Terminal, which would lend it its own
permissions. Note every permission prompt. Record results in docs/TEST_REPORT.md. Order: E1, E2, E6, then E3, E5, E4. The program for
a first round of E1, E2 and E6 is in [tools/mac-spike](tools/mac-spike/README.md); it still runs from Terminal.

| | Experiment | Passes when | If it fails |
|---|---|---|---|
| E1 | Mute by flag and by volume 0, on built-in and Bluetooth outputs. `kill -9` the program 50 times each; log off, sleep, unplug, change the output. | The watchdog restores 50 of 50. After log-off or unplugging, audio returns within 5 s of the automatic start or of the return of the device. | **Stop the project** |
| E2 | Detect recording by Wispr Flow, superwhisper, a browser and Apple Dictation: 60 starts each, then 1 h idle with Siri on | At least 59 of 60, and no mute in the idle hour | Apple only: mark experimental. All: another trigger is needed, or **stop** |
| E3 | The recordings of the Windows test, at least 40 utterances, microphone already open, 1 h running | p95 from speech to mute at most 30 ms above Windows on the same recordings, no drop-outs | Second capture method, then **stop** |
| E3b | The same with the microphone closed at first: from the start of recording in the other program to the mute | p50 and p95 are known. Polling (up to 200 ms) and opening the microphone come on top of the detector. | The owner decides whether the first words may be disturbed |
| E4 | Process tap as a mute: kill, freeze, refuse the permission | Silence within 50 ms; audio returns within 1 s after a kill and 3 s after a freeze | No rules per application, no HDMI |
| E5 | Bluetooth: built-in and headset microphone, AirPods and a classic headset | The built-in microphone never causes call mode; the change is seen in 20 of 20 | No headset trigger |
| E6 | Together with dictation programs that mute or pause by themselves, all orders of start and end | No order leaves silence or a wrong volume | Stand aside for these programs; if few users are left then, **stop** |

**Gate:** E1, E2, E3 and E6 must pass. E4 and E5 only decide what comes after the first release. The 30 ms are a proposal: Windows itself
measured a p95 of 180 ms in 3.0.0 with 8 utterances and 125 ms earlier with 40 (docs/TEST_REPORT.md).

## Stage 2: prepare the shared code (on Windows)

Small changes, each with unchanged Windows behaviour and all tests passing. What would go wrong today [C]:

* `VelopackBackend.IsSupported` requires `IsPortable: false`, but Velopack 1.2.161 always reports `true` on macOS. Updates would be
  **silently off**. `ChannelName` starts with `win-`.
* `OnlyWhenMicrophoneInUse` is on by default. An adapter that cannot name microphone users leaves the program in Standby for ever.
* An Exclude, Duck or Custom rule switches to application sessions. Without sessions **nothing is muted and nothing is reported**.
* Only `COMException` is treated as a passing device error.
* `SingleInstance`, the **watchdog** and the update path use named events, which .NET does not offer outside Windows. The watchdog creates
  one before it waits for the process, so without a change it would not start at all.

| | Change | Size |
|---|---|---|
| 1 | Separate `TrayGlyph`, the file logger and the product version from Windows Forms | S |
| 2 | Core: capability flags (sessions, microphone users, headset profile, mute) and a neutral device exception, with tests | M |
| 3 | Platform factory for `AppHost` and `Watchdog`; interfaces for autostart and single instance. **Touches recovery**: also run the crash test. | M |
| 4 | New `EvoMute.Hosting` (net11.0): start-up, watchdog, hang recovery, texts, report | M |
| 5 | New `EvoMute.Presentation` (net11.0): the view models. They use no WPF types, but five files need Infrastructure, so this follows 3 and 4. | M to L |
| 6 | Split the tests into portable and Windows | M |
| 7 | Update channel and support check per system | S |
| 8 | `osx-arm64` in the portable projects only. In `Directory.Build.props` it breaks the locked restore of the Windows release. | S |
| 9 | Texts, application lists and path redaction per system | S |

Changes 2 and 7 are useful even without macOS. The others should wait for the gate.

## Stage 3: macOS application

New projects `EvoMute.Audio.Mac`, `EvoMute.Platform.Mac`, `EvoMute.App.Mac` and the native library. Size L.

* **Audio callbacks stay native** and fill a ring buffer that a .NET thread reads, because a garbage collection can stop managed code.
* Journal entries use the device UID, not the numeric id, which changes.
* Cover the default output and the separate output for alerts, as Windows covers its defaults.
* Without a mute control use volume 0. Without either, say so and do not claim to be muted.
* Autostart with `SMAppService`; one instance with a file lock and a socket; sleep and log-off from `NSWorkspace` and `SIGTERM`.
* Watchdog: a launch agent or a child process, whichever survives in E1.
* If taps are added: a native guard stops the tap when .NET gives no sign of life, since a frozen engine would keep the silence.
* **Menu bar:** state, on/off, pause, mute now, restore audio, microphone, output, settings, updates, quit. Monochrome template icon whose
  states differ in shape. No Dock icon.
* **Window:** General, Detection, Shortcuts, About and diagnostics, in system colours.
* **Onboarding:** explain, ask for the microphone, test, offer autostart. Ask for no other permission unless E1 or E2 shows
  that one is needed.

## Stage 4: release

* Build, sign and notarize on the Mac with a second local runner and its own workflow, so that a notarization problem cannot block Windows.
* Own entitlements with `device.audio-input`; the default file of Velopack lacks it [D].
* `EvoMute-X.Y.Z-Setup-osx-arm64.pkg`, `EvoMute-X.Y.Z-Portable-osx-arm64.zip`, channels `osx-arm64-stable` and `osx-arm64-beta`.
* Keep the bundle id and team stable, or users lose the microphone permission with an update.
* Start as a beta. Test installation, update and way back on a clean account first.

## Main risks

1. Too few users, because dictation programs already do it. Stage 0 decides.
2. Audio stays muted after a crash or a device change. E1 decides.
3. Dictation is not recognised reliably. E2 decides; without it, D2 shows that users are interrupted constantly.
4. EvoMute and a dictation program save and restore each other's mute. E6 decides.
5. A signing mistake: no microphone prompt, or permissions lost after an update.
6. One maintainer, two systems. The Windows release must not wait for macOS.

## Sources

* [.NET 11 systems](https://github.com/dotnet/core/blob/main/release-notes/11.0/supported-os.md),
  [NativeAOT cross-compilation](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/cross-compile),
  [.NET on macOS, entitlements](https://learn.microsoft.com/en-us/dotnet/core/deploying/macos)
* [ONNX Runtime 1.24.1 release notes](https://github.com/microsoft/onnxruntime/releases/tag/v1.24.1),
  [macOS 27 and Intel](https://www.macrumors.com/2026/09/24/macos-golden-gate-features-removed/)
* [Core Audio taps](https://developer.apple.com/documentation/coreaudio/capturing-system-audio-with-core-audio-taps),
  [outputs without volume and mute](https://developer.apple.com/forums/thread/848578),
  [missing notifications](https://developer.apple.com/forums/thread/770348),
  [Apple Dictation](https://github.com/raineorshine/dictation-glow/blob/main/docs/detection.md)
* [Wispr Flow muting](https://docs.wisprflow.ai/articles/7231650589-auto-mute-music-while-dictating-on-macos-how-audio-detection-works),
  [tap as a mute, Raycast](https://github.com/raycast/extensions/blob/main/extensions/screen-casting/swift/Sources/ScreenCapture/SpeakerMute.swift),
  [Bluetooth call mode](https://github.com/vespertineapp/Vespertine) (GPLv3, do not copy code)
* [Velopack cross-compiling](https://docs.velopack.io/packaging/cross-compiling),
  [Velopack signing](https://docs.velopack.io/packaging/signing),
  [Apple enrolment](https://developer.apple.com/programs/enroll/),
  [code signing requirements](https://developer.apple.com/documentation/technotes/tn3127-inside-code-signing-requirements)
