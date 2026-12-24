# Test plan

Results are in [docs/TEST_REPORT.md](docs/TEST_REPORT.md).

| Level | How | Needs |
|---|---|---|
| Unit | `dotnet test --project tests/EvoMute.UnitTests -c Release` | nothing; also in CI |
| Integration, VAD | `dotnet test --project tests/EvoMute.IntegrationTests -c Release --filter-not-trait "Category=Hardware"` | nothing; also in CI |
| Integration, audio | the same without the filter | an audio output that is not muted |
| Detector comparison | `EvoMute.Bench vad` | installed Windows voices |
| Latency | `EvoMute.Bench latency`, about 5 min | an audio output; it is muted repeatedly |
| Crash | `pwsh scripts/crash-test.ps1 -App <EvoMute.Wpf.exe>` | an audio output |
| Packaged program | `pwsh scripts/smoke-test.ps1 -Zip <portable zip>`, after `scripts/publish.ps1` | nothing; uses a separate name and stays switched off |
| Endurance | start EvoMute, then `pwsh scripts/soak-test.ps1 -Hours 24` | a microphone; no sleep |

## Mandatory scenarios

A = automated, H = automated on real hardware, M = manual.

| # | Scenario | Type | Manual steps and expected result |
|---|---|---|---|
| 1 | Speech while music plays | A, H, M | Play music in Spotify and dictate in ChatGPT. Music stops on the first word; the dictation is complete. |
| 2 | End of speech | A, H, M | Stop speaking. Music returns after about 1.2 s at the same volume. |
| 3 | Short pauses | A, M | Read a paragraph aloud. Music does not come back between words. |
| 4 | Speech during restore | A, M | Set the fade to 1000 ms and speak while music fades in. It mutes again; the volume is unchanged afterwards. |
| 5 | Music without speech | A, M | 10 min of songs with vocals on headphones, saying nothing. No mute. Repeat on loudspeakers and note the mutes. |
| 6 | Ambient noise | A, M | Fan or open window for 5 min. No mute. |
| 7 | Cough and keyboard | A, M | Type for 1 min, cough 10 times. Note the number of mutes. |
| 8 | Headphones disconnected | A, M | Switch the headset off while speaking, then on. Speakers and headset both end unmuted. |
| 9 | Microphone changed | A, M | Choose another microphone in the menu. The level meter follows it. |
| 10 | Default device changed | A, M | Change the output in Windows while muted. The new one is muted too; both are restored. |
| 11 | Sleep and resume | A, M | Sleep while speaking, then wake. Audio is on and detection works within 5 s. |
| 12 | Exit while muted | A, M | "Mute now", then "Exit". Audio is back. |
| 13 | Process killed | H, M | "Mute now", then end the main EvoMute process in Task Manager. Audio is back within 1 s. |
| 14 | Restart after a crash | A, H | |
| 15 | User changes the volume | A, M | Press volume up while muted. Windows unmutes and EvoMute leaves it alone. |
| 16 | ChatGPT and Spotify together | M | As 1, for 10 min in mode "Selected applications". |
| 17 | Started twice | H | |
| 18 | Start at sign-in | H (command), M | Sign out and in. The icon appears without a window. |
| 19 | Install, update, uninstall | H | |
| 20 | 24 hours | M | Endurance script. No growth in memory or handles. |

## Headset trigger and calls

| # | Scenario | Expected |
|---|---|---|
| 21 | 20 dictations with music, trigger "the headset microphone is in use" | silent within 1 s, music only in good quality, 20 of 20 |
| 22 | Dictate again within 3 s | no sound in between |
| 23 | Start EvoMute during a dictation | as 21, if the headset was seen in music mode before |
| 24 | Real call in Teams, Zoom and Discord, both triggers | the other person is audible throughout |
| 25 | Call in a browser | is muted, as documented; the shortcut turns it off |

Before a public beta: scenarios 21 to 25 with three headset brands and one USB microphone, 8 hours of use, 10 times sleep, 5 users for
3 days. Pass: no stuck mute, no early return. Before a paid version: 8 headsets, 24 hours on 3 computers, 30 users for 14 days.

## Bluetooth check (Soundcore Life Q30)

1. Microphone = computer or USB, output = headset. Music keeps full quality; scenarios 1 and 2 pass.
2. Microphone = headset. The warning is shown and the drop in quality is audible as documented; scenarios 1 and 2 still pass.
