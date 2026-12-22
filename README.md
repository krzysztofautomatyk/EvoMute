# VoiceMute

*[Polska instrukcja](README.pl.md)*

Mutes your music while you dictate and brings it back when you finish. It sits near the clock in Windows and works with programs that
use a Windows microphone. The microphone is analysed only in your computer's memory: no recording, no account, no internet.

**Made for headphones and dictation.** With loudspeakers, voices in the music can trigger it.

## Install

1. Run `VoiceMute-1.4.0-x64-setup.exe`. No administrator rights and no .NET are needed. Tested on Windows 11. Windows 10 22H2 and the
   `arm64` installer are untested.
2. Windows may show a blue warning, because the file is not signed yet. Continue only if you got it from the official page:
   **More info > Run anyway**. To check the file, compare `Get-FileHash <file>` with `SHA256SUMS.txt`.
3. The settings open. Play music and say something: it should go quiet.

Update: run the newer installer. Uninstall: Windows Settings > Apps > VoiceMute; you are asked whether to delete settings and logs.

## Two ways to mute

| Mute when | Good for |
|---|---|
| **I speak** (default) | A USB, laptop or camera microphone. VoiceMute listens only while another program uses a microphone. |
| **the headset microphone is in use** | Bluetooth headsets. Silence from the moment a program opens the headset microphone until the headset sounds good again. |

Bluetooth headsets switch to a poor-sounding call mode while their microphone is in use. Windows often needs about 5 seconds to switch
back. VoiceMute cannot shorten that, but it keeps the music silent until then. A separate microphone avoids the switch altogether.

## Calls

During calls in Teams, Zoom, Discord and similar programs VoiceMute does nothing, so that you hear the other person. The list is under
**Advanced**. It cannot recognise a call in a browser: turn it off with `Ctrl+Alt+M` first.

## Icons

| Icon | Meaning |
|---|---|
| green ring with a dot | ready, microphone closed |
| green disc with bars | listening |
| orange square with X | audio muted |
| grey ring with a bar | turned off |
| red triangle | microphone missing or another problem |

Double-click for settings, right-click for the menu. Windows may hide the icon behind the arrow next to the clock.

## If something is wrong

* **Sound is still muted** after a power cut or crash: start VoiceMute again, or unmute in Windows.
* **It does not react:** it waits until another program uses a microphone. To react always, clear "Listen only while another
  application uses a microphone". Also check Windows Settings > Privacy & security > Microphone.
* **Sound stops and you do not know why:** "Recent mutes" in the settings shows every mute. No entry means another cause.
* **It reacts too often or too late:** change the sensitivity. It reacts to anyone speaking nearby, not only to you.
* **Report a problem:** "Save diagnostic report..." writes a zip file without sound and without your Windows user name.

More: [privacy](PRIVACY.md), [adding a language](docs/LANGUAGES.md), [test results](docs/TEST_REPORT.md),
[development](CLAUDE.md), [architecture](ARCHITECTURE.md).
