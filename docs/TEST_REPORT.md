# Test report, version 3.0.0

2026-12-25, Windows 11 Pro 10.0.22631, x64, .NET SDK 11.0.100, branch `modernization/evomute-3`. One computer; output: television over HDMI;
**no microphone and no Bluetooth headset connected.**

| Test | Status | Result |
|---|---|---|
| Before any change (2.5.0) | PASS | 289 unit, 110 WPF, 7 integration |
| `dotnet build EvoMute.slnx -c Release` | PASS | 0 warnings, 0 errors |
| `dotnet format whitespace --verify-no-changes` | PASS | - |
| Unit tests | PASS | 294 of 294 |
| WPF tests: view models, real window outside the screen, approved pictures | PASS | 189 of 189 |
| Integration tests with hardware | PASS | 12 passed, 1 skipped (no Bluetooth output) |
| Crash test (`scripts/crash-test.ps1`) | PASS | 12 of 12; volume 0.500 before and after |
| Real buttons against the real output (`scripts/ui-audio-test.ps1`) | PASS | 9 of 9: test, mute, restore, pause, killed process, leaving while muted |
| Every page of the running program, 2 themes, 2 languages (`scripts/capture-ui.ps1`) | PASS | 40 captures, a sample looked at |
| Scaling 100, 125, 150, 200 %, windows down to 640 x 420 | PASS | drawn at these scales; the display itself was not switched |
| Update of an installed test copy, 2.0.0 (this code) to 3.0.0, through the new page | PASS | health check passed, settings kept; test copy removed |
| Settings written by the released 2.5.0 read by 3.0.0 | PASS | profile, rules, accent and times unchanged |
| Portable x64 package (`scripts/smoke-test.ps1`), packages x64 and ARM64 (`scripts/publish.ps1`) | PASS | checksums, SBOM and notices verified by the script |
| Speech with a real microphone, Bluetooth headsets, calls, sleep, 24 hours | BLOCKED | no such device connected; `MANUAL_TEST_PLAN.md` |
| Real global shortcuts (`scripts/shortcut-test.ps1`) | BLOCKED | in this session simulated keys did not reach even a minimal test program; the actions themselves pass in `ShortcutTests` |
| Narrator, a real contrast theme, a display at another scale, Windows 10, ARM64 at run time | NOT RUN | - |
| Study of the first start with 10 people | BLOCKED | needs the owner |

Findings on the way: WPF draws nothing while the display sleeps, so captures were empty once; the script now keeps it on and refuses
empty pictures. The crash test failed once because it ran without an instance name beside the installed copy, which left the volume at
0.1 for some minutes; it was set back to 0.5 by hand and the script now sets its own name.

# Test report, version 2.5.0

2026-12-24, Windows 11 Pro 10.0.22631, x64, .NET SDK 11.0.100, the release commit of 2.5.0 (after `f2d5bca`).

| Test | Status | Result |
|---|---|---|
| `dotnet build EvoMute.slnx -c Release` | PASS | 0 warnings, 0 errors |
| `dotnet format EvoMute.slnx --verify-no-changes` | PASS | - |
| Unit tests | PASS | 289 of 289 |
| WPF view model tests | PASS | 110 of 110 |
| Integration tests without hardware | PASS | 6 of 6; `MediaPlaybackTests` left out, it would have paused the players in use |
| Tests with `Category=Hardware` | PASS | 5 passed, 1 skipped (no headset); output: television over HDMI |
| Independent read-only review of the changes | PASS after fixes | seven defects and five smaller points found and fixed; three have new unit tests |
| Portable x64 package: start switched off, `--exit` (`scripts/smoke-test.ps1`) | PASS | no error in the log; the same test fails when `onnxruntime.dll` is removed |
| winget manifest (`winget validate`) | PASS | made from a locally built installer, not submitted |
| ARM64 publish | PASS | the program and `onnxruntime.dll` are ARM64 binaries |
| ARM64 at run time | NOT VERIFIED | - |
| Window in Polish: the three first-start questions, advanced switch, Automation page | PASS | captured and looked at; no microphone connected |
| Memory, window open, then closed for 10 to 40 s | PASS | working set 190 MB, then 6 to 19 MB; private 97 MB, then about 70 MB; one computer |
| Update of an installed copy from GitHub, 2.4.1 to 2.4.2 | PASS | recorded as installed in its `update.json`; one computer |
| Crash test (`scripts/crash-test.ps1`) | PASS | 12 of 12: three modes, restored by the watchdog and at the next start; output: television over HDMI |
| Latency (`EvoMute.Bench latency 5`) | PASS | replayed speech, 8 utterances: onset to muted p50 122 ms, p95 180 ms; end to unmuted p50 1251 ms (release 1200 ms); without opening the microphone |
| Browser question, calibration, microphone following, loudspeaker break with real devices | NOT VERIFIED | simulated devices only |
| Restart after a hang, with a real hang | NOT VERIFIED | simulated only |
| Release signing with the owner's key; `setup-runner.ps1 -ForOneRelease`; the changed workflows | NOT VERIFIED | signing was tried with a throwaway key |
| Bluetooth headsets, calls, games, sleep, sign-out, 24 hours, Windows 10 | NOT VERIFIED | - |

# Test report, version 2.2.0, final audit

2026-12-23, Windows 11 Pro 10.0.22631, x64, .NET SDK 11.0.100, commit `3b1685a`. Verdicts are in `FINAL_AUDIT.md`.

| Test | Status | Result |
|---|---|---|
| `dotnet build EvoMute.slnx -c Release` | PASS | 0 warnings, 0 errors |
| Unit tests | PASS | 237 of 237 |
| WPF view model tests | PASS | 84 of 84 |
| Integration tests without hardware | PASS | 6 of 6 |
| Release assets on GitHub against local `artifacts/release` | PASS | 16 of 16 same SHA-256; `SHA256SUMS.txt` verifies |
| Update address built into packages | PASS | present in four `nupkg` and two portable zips |
| Releases readable without credentials | FAIL | HTTP 404, private repository |
| Authenticode signature of the installers | FAIL | not signed |
| Published portable x64: start, idle, `--exit`, muting off | PASS | see `PERFORMANCE_REPORT.md` |
| `EvoMute.Bench vad` | PASS | no missed utterance; see `PERFORMANCE_REPORT.md` |
| `Setup.exe`, update and rollback of an installed package | PENDING MANUAL VALIDATION | not repeated |
| ARM64 at run time | PENDING MANUAL VALIDATION | - |
| Tests with `Category=Hardware`, latency bench, crash test | PENDING MANUAL VALIDATION | not run: they mute the real output |

# Test report, version 2.0.0-beta.1

2026-12-23, Windows 11, x64.

| Test | Result |
|---|---|
| Release build of the solution | no errors, no warnings |
| Unit tests | 237 passed |
| Integration tests without hardware | 6 passed |
| View model tests of the WPF application | 74 passed |
| Updates, installed test package | see `UPDATE_QUALIFICATION_REPORT.md` |
| WPF window: every section in light and dark theme, Polish and English, captured and looked at | passed after two fixes |
| WPF window: every keyboard focusable element has a name (UI Automation, English) | passed; not a screen reader test |
| WPF idle CPU, automation disabled, 20 s after 30 s | tray only 141-281 ms, Overview open 484 ms |
| WinForms application: start with a test data folder, listen, `--exit` | passed |
| WPF application: start with a test data folder, settings window in Polish and English, `--exit` | passed |
| WPF application with muting enabled: reaches listening, no journal or process left after `--exit` | passed |
| Application rules and suspension with simulated devices and processes | passed (included above) |
| WPF application: Applications window opened and captured with test rules | passed |
| Profiles: switching, automatic activation, import and export, a switch during a mute with the device unplugged (simulated) | passed (included above) |
| WPF application: Profiles window opened from the settings window and captured in Polish, muting disabled | passed |
| `scripts/publish.ps1` (before the rules): installers and portable zips for x64 and arm64, SBOM, checksums | built |

NOT VERIFIED: profiles with real programs and devices, the profile menu and the Profiles buttons by hand, a profile
switch during real muting, the WinForms window following a profile switch, application rules on real audio sessions (session volume, the StarCraft and suspend scenarios, a game with voice
chat), the WPF tray menu, notifications and shortcut by hand, dialogs from the tray, muting of real audio by the WPF
application, light theme, high contrast, scaling above 100 %, keyboard and screen reader use, the built installers, ARM64 at
run time, migration from a real VoiceMute installation, hardware tests.

# Test report, version 1.4.0

2026-12-22, Poly Bluetooth headset, Windows 11.

| Test | Result |
|---|---|
| Unit 104, integration VAD 6 | 110 passed, 0 failed |
| Audio output of the headset: three modes, recovery, device list, profile in idle | 6 passed, 0 skipped |
| Killed process, published build, output of the headset: 3 modes, by watchdog and by next start | 12 checks passed |
| Install, update while running, autostart command, uninstall, published files under a test name | 11 checks passed |
| A test program named Zoom opens the headset microphone | recognised as a call; audio stopped for 0.6 s, then stayed on |
| Another program opens the microphone afterwards | muted; audio restored 0.2 s after the return to A2DP |

The last two used a test copy that muted the unused S/PDIF output, next to the installed 1.3.0.

NOT VERIFIED: a real call, real use of 1.4.0, other headset brands, the loudspeaker warning in use, user switching, an update from an
older real installation, and everything marked so below.

---

# Test report, version 1.3.0

2026-12-22, Poly Bluetooth headset.

| Test | Result |
|---|---|
| Unit 93, integration VAD 6 | 99 passed, 0 failed |
| Real headset, test copy of the application, another program opens and closes the microphone | muted 0.6 s before Windows showed the microphone as open; headset back in A2DP 5.2 s after release; audio restored 0.2 s later |
| Installed 1.2.0 during the same run | restored 1.1 s after release, about 4 s too early |

In that test the headset really changed its profile, but the test copy muted the unused S/PDIF output, so that it did not interfere with
the installed version. Muting the headset itself was not part of it.

Log of the installed 1.3.0 in real use on the same headset, three dictations (Brave twice, Claude once): muted 0.8 s before the
microphone was shown as open; back in A2DP 5.0 to 5.2 s after release; audio restored 0.2 s later each time; no warnings or errors.

NOT VERIFIED: other headsets, LE Audio, a headset stuck in call mode (only simulated), starting during call mode, an update from an
older real installation. `install-test.ps1` builds its own installer from the published files; the release file itself was only
checked by hash. The latency of 1.0.0 below does not include opening the microphone when dictation starts, which is now the default.

---

# Test report, version 1.2.0

2026-12-22, Poly Bluetooth headset. Only the headset trigger was added; the results of 1.1.0 below still describe the rest.

| Test | Result |
|---|---|
| Unit 90, integration VAD 6 | 96 passed, 0 failed |
| A second program opened and closed the headset microphone | Windows reported it within about 0.1 s; one check takes at most 5 ms |
| Test copy started while the microphone was already in use | recognised, muted, restored on exit |

NOT VERIFIED: the complete change from music to call mode and back with real dictation, because the installed 1.0.0 kept the microphone
open all the time; other headsets; LE Audio.

---

# Test report, version 1.1.0

2026-12-22, same computer as below, output and microphone: Poly Bluetooth headset. Version 1.0.0 was running at the same time.

| Test | Result |
|---|---|
| Unit | 86 passed, 0 failed |
| Integration: VAD 6, real audio output 5 | 11 passed, 0 failed |
| Killed process: 3 modes, by watchdog and by next start | 12 checks passed |
| Install, update while running, autostart command, uninstall (separate test name) | 11 checks passed |
| Speech onset to muted output, replayed speech, 8 utterances | p50 57 ms, maximum 146 ms; none missed |
| End of speech to restored output, 7 utterances | p50 1234 ms, p95 1260 ms |
| Memory shortly after the first start, settings window open | private 37 MB, working set 96.5 MB; watchdog 6 and 22 MB |

The installed 1.0.0 reached a working set of 107 MB with its window opened, above the target of 100 MB. Private memory is about a third.

False mutes, live headset microphone (numbers only, nobody was asked what made the sound):

* 10 minutes: rule of 1.0.0 23 mutes, new rule 20. Most were clear speech.
* 4 minutes: nothing was playing; 3 mutes, 2 of them sounds shorter than 0.3 s.
* Listening only during dictation removes mutes at other times. This was tested with simulated devices. On this computer it could
  not be observed, because the installed 1.0.0 kept the microphone in use.

NOT VERIFIED in 1.1.0: real dictation, 24 hours, user switching, light theme, scaling above 100 %, a saved report opened by a user,
upgrade of a real 1.0.0 installation (only 1.1.0 over 1.1.0), and everything marked so below.

---

# Test report, version 1.0.0

2026-12-22, Windows 11 Pro 10.0.22631, Intel i7-8700K (12 logical processors), .NET SDK 11.0.100.
Outputs: Soundcore Life Q30 (Bluetooth) in the first part of the session, LG TV (HDMI) after the headset disconnected.
The only microphone was that of the headset.

## Performance of the 2.0 builds (2026-12-23)

Windows 11, x64, one computer. Automatic muting off unless noted; no audio output was changed. `scripts/bench-app.ps1`,
ReadyToRun self-contained builds; five starts each.

| Measure | WinForms | WPF |
|---|---|---|
| Start to visible window, median (range) | 1.9 s (1.0-2.5) | 2.5 s (1.7-3.1) |
| Idle in the tray, CPU in 60 s of one core (measured before the start-time fix of the script) | 0.72 s | 0.59-0.69 s |
| Private memory, program + watchdog | 30.1 + 6.8 MB | 41.6 + 7.7 MB |
| Working set, program + watchdog | 81 + 23 MB | 110 + 28 MB |

The WPF working set is above the 100 MB target and idle CPU is at about 1 % of one core, the target. The packed WPF build is not
ReadyToRun (start median 3.1 s in the same kind of run). WPF release: installer 95 MB x64 and 87 MB ARM64, portable zip 87 and
81 MB, update package 87 and 81 MB (no deltas).

`EvoMute.Bench vad`, generated speech and noise, Silero with sensitivity 0.65 and activation 60 ms: speech onset to decision in
audio time p50 62-84 ms, p95 106-202 ms, none of 40 utterances missed in any condition, 0.5 false mutes per minute of
instrumental music and none for the noises, 0.81 % of one core. (The default sensitivity is 0.5.) `EvoMute.Bench load`, 10.2 minutes of real-time audio through
detector and coordinator with simulated outputs: 1.54 % of one core including the replay timer, private memory 61.8 MB at the
start, end and maximum.

NOT VERIFIED: CPU while listening to a real microphone, mute and restore times of the 2.0 build on a real output, profile
switch time, many sessions, animation and update overhead, growth over 24 hours.

## Automated tests

| Suite | Result |
|---|---|
| Unit | 64 passed, 0 failed |
| Integration, VAD with the real model | 6 passed, 0 failed |
| Integration, real audio output | 5 passed, 0 failed, on the headset and again on the TV (application mode had nothing to mute on the TV) |
| Killed process (`crash-test.ps1`): 3 modes, by watchdog and by next start | Headset: 12 checks passed. Repeated on the TV with the final build: complete silence and ducking passed; application mode could not be tested there, because no application had an unmuted session |
| Installation (`install-test.ps1`): install, start, autostart command, update while running, uninstall while running | 10 checks passed |
| Portable zip: starts and exits | passed |
| Vulnerability audit, transitive | none known |
| Licence audit | 5 packages, all MIT |

## Performance

| Target | Measured | Verdict |
|---|---|---|
| Mute p95 < 150 ms | p50 80 ms, **p95 125 ms**, max 156 ms; 40 of 40 utterances | met, with the limits below |
| Restore follows the setting | 1200 ms release: unmuted after p50 1294 ms, p95 1315 ms | met; detector tail and frame rounding add about 0.1 s |
| CPU < 1 % | detector and coordinator under continuous audio: 0.10 % of one core by process time; 0.34 % of one core by detector benchmark | met |
| RAM < 100 MB | published build: private 28.6 MB, working set at most 76 MB; watchdog: private 6.2 MB, working set 22 MB | met; the sum of both working sets is 98 MB and counts shared pages twice |
| No memory growth | 10.2 min of continuous audio: 63.7 MB at the start, 62.9 MB at the end (test tool); 9 min application: 28.5 and 28.6 MB, handles 377 and 368 | no growth in this time |
| 24 h stable | | **NOT VERIFIED** |

The latency, load and 9-minute runs were made just before the last change, which only resumes listening after a cancelled
sign-out. All automated tests were repeated on the final build.

Limits of these numbers:

* **Latency** is measured from the moment the first speech sample would leave the microphone until Windows reports the output as
  muted. The audio was replayed synthetic speech. The delay of the microphone itself is not included; Bluetooth headsets add a
  noticeable amount. Quiet or noisy speech is slower: p95 about 190 to 200 ms in audio time (DECISIONS.md, D1 and D2).
* **CPU by process time** undercounts very short bursts, so the detector benchmark is the safer figure.
* The 9-minute application run had **no microphone**, because the headset was off. CPU of WASAPI capture was not measured.

## Observed with the real microphone

With the headset microphone (opened in 17 ms, packets every 9 to 18 ms), the application detected live speech, muted, held the mute
through pauses and restored on exit, in Polish and English and in two modes. Who or what was speaking was not checked.
While a measurement was running the headset disconnected. VoiceMute moved to the new default output by itself.
An interrupted benchmark left the headset muted for about ten seconds; `VoiceMute.exe --restore` repaired it from the journal.

## Mandatory scenarios

| # | Scenario | Result |
|---|---|---|
| 1, 2 | Speech start and end | automated PASS; real music with dictation NOT VERIFIED |
| 3, 4 | Pauses; speech during restore | automated PASS |
| 5 | Music without speech | instrumental PASS (0.5 false mutes per minute); vocals and real listening NOT VERIFIED |
| 6 | Ambient noise | synthetic noise PASS; real room NOT VERIFIED |
| 7 | Cough, keyboard | synthetic PASS (0 false mutes); real sounds NOT VERIFIED |
| 8 | Headphones disconnected | simulated PASS; deliberate test on hardware NOT VERIFIED |
| 9, 10 | Microphone or default output changed | simulated PASS; change of default output also observed on hardware |
| 11 | Sleep and resume | simulated PASS; real sleep NOT VERIFIED |
| 12 | Exit while muted | automated PASS |
| 13, 14 | Killed process, restart after crash | PASS on hardware |
| 15 | User changes the volume | simulated PASS; volume keys NOT VERIFIED |
| 16 | ChatGPT and Spotify together | NOT VERIFIED |
| 17 | Started twice | PASS |
| 18 | Start at sign-in | registered command PASS; real sign-in NOT VERIFIED |
| 19 | Install, update, uninstall | PASS for x64; ARM64 NOT VERIFIED |
| 20 | 24 hours | NOT VERIFIED |

Also NOT VERIFIED: Windows 10, light theme, display scaling above 100 %, tray menu by hand, the CI workflow on GitHub.
Steps for all of these are in [TEST_PLAN.md](../TEST_PLAN.md).
