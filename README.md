<p align="center"><img src="assets/logo/evomute-256.png" width="128" alt="EvoMute logo"></p>

# EvoMute

*[Po polsku](README.pl.md)* · [User guide](docs/USER_GUIDE.md)

Intelligent, privacy-first audio muting and ducking for Windows: your music gets quiet while you speak and comes back when you
finish. It sits near the clock and works with programs that use a Windows microphone. Speech is detected in your computer's
memory: no recording, no account, no telemetry. The only use of the network is looking for updates, which you can turn off.

<p align="center"><a href="assets/video/evomute-en.mp4"><img src="assets/video/loop-en.webp" width="800" alt="Animation: music goes silent while you speak and returns when you stop"></a></p>

▶ **[Watch the 1-minute animation](assets/video/evomute-en.mp4)**: the problem and how EvoMute solves it (an illustration, draft version).

> **Status: 3.0.0, not released yet.** Automated tests pass. Headsets, games, calls, sleep and long runs have **not been validated on real
> hardware**. See [MANUAL_TEST_PLAN.md](MANUAL_TEST_PLAN.md). Changes: [CHANGELOG.md](CHANGELOG.md).

**[⬇ Download for Windows](https://github.com/krzysztofautomatyk/EvoMute/releases/latest)** (take `EvoMute-<version>-Setup-win-x64.exe`)

**Made for headphones and dictation.** With loudspeakers, voices in the music can trigger it.

| | |
|---|---|
| ![Overview](assets/screenshots/overview.png) | ![Automation](assets/screenshots/automation.png) |
| ![Profiles](assets/screenshots/profiles.png) | ![Keyboard shortcuts](assets/screenshots/shortcuts.png) |

## Features

* Mute everything, lower the volume, or act only on chosen programs.
* A rule per application: mute, lower, lower relative to its own volume, exclude, or suspend EvoMute while it runs.
* Profiles (Default, Gaming, Work, Meetings, Streaming and your own), switched by hand or by a running program.
* Global shortcuts, including one that restores audio at once.
* Your own volume and mute changes always win; a journal and a watchdog undo muting after a crash.
* Updates with a choice of channel, and a way back to the previous version.
* English and Polish; [more languages](docs/LANGUAGES.md) can be added.

* **Pause instead of only muting.** Turn on "Pause players while muted" and music or video that Windows shows in its
  media controls pauses while you speak, then resumes. It is off by default. Application rules that leave a program
  alone also keep it playing (not possible for Firefox, which reports no name).

## Requirements and installation

Windows 11 x64. Windows 10 22H2 and ARM64 are built but **not tested**. No .NET and no administrator rights are needed.

1. Download `EvoMute-<version>-Setup-win-x64.exe` from [Releases](https://github.com/krzysztofautomatyk/EvoMute/releases). `EvoMute-<version>-Portable-win-x64.zip` runs without installing
   but does not update itself.
2. The files are **not signed**, so Windows may warn. Continue only if you got them from this repository; compare
   `Get-FileHash <file>` with `SHA256SUMS.txt`, then **More info > Run anyway**.
3. If you have an earlier EvoMute installed from a `-setup.exe` file, uninstall it first.

**First run:** EvoMute asks when to mute and which devices to use, and lets you test it. You can skip this and run it again from
*Settings*.

## Why not the Windows setting?

Windows can lower other sounds itself (*Sound settings > More sound settings > Communications*). It acts while a program that
Windows counts as a call is running, not when you speak, and dictation programs need not count as one. EvoMute listens for your
voice (or watches for the headset microphone), restores exactly what it changed, and has rules for each program.

## Applications

Open *Applications*. Programs with sound are listed; you can also add a name, a file or a pattern such as `game*`. Search, filter,
sort, select several and give them one policy, or reset them. Rules belong to the active profile.

A program with a single sound stream cannot keep its music and its voice chat apart.

## Profiles, games and music

* **Gaming:** give the Gaming profile the programs that should activate it.
* **StarCraft** and other games with voice chat: a rule `StarCraft*` with *Suspend EvoMute while it runs* leaves everything alone
  during the game. Not yet verified with the real game.
* **Teams, Zoom, Discord:** *Do nothing during calls* is on by default. When a browser records, EvoMute asks whether it is a
  call; answer yes and it does not mute while the browser records.
* **Spotify:** *Lower to a level* quiets only Spotify while you speak.

## Shortcuts and tray

| Shortcut | Does |
|---|---|
| `Ctrl+Alt+M` | enable or disable |
| `Ctrl+Alt+Shift+R` | restore audio and pause |

Pause, profiles and opening the program can have shortcuts of your own. The tray icon shows the state; its menu switches profiles,
pauses and opens the window.

## Bluetooth headsets

While a headset microphone is in use, Windows switches the headset to a poor-sounding call mode and often needs some seconds to
return. EvoMute cannot shorten that; with the trigger *the headset microphone is in use* it keeps the music silent until then. A
separate microphone avoids the switch.

## Updates and going back

Installed copies can check [GitHub Releases](https://github.com/krzysztofautomatyk/EvoMute/releases) (*Updates*): notify (default), download, install when idle, only on
request, or off; stable or beta channel. Audio is restored before anything is installed. *Restore previous version* goes back, and a
version that does not start is undone by itself. See [UPDATE_ARCHITECTURE.md](UPDATE_ARCHITECTURE.md). An installed copy has updated itself from GitHub from 2.4.1 to 2.4.2
(one computer).

## Privacy and limits

[PRIVACY.md](PRIVACY.md) lists what is stored. EvoMute reacts to anyone speaking near the microphone, not only to you.
Sound stays muted? [RECOVERY_GUIDE.md](RECOVERY_GUIDE.md).

## Help and development

Problems and ideas: [GitHub Issues](https://github.com/krzysztofautomatyk/EvoMute/issues), see [SUPPORT.md](SUPPORT.md). Security: [SECURITY.md](SECURITY.md).

Build from source: [BUILD.md](BUILD.md). Also [ARCHITECTURE.md](ARCHITECTURE.md), [CONTRIBUTING.md](CONTRIBUTING.md),
[test results](docs/TEST_REPORT.md), [ROADMAP.md](ROADMAP.md), [RELEASE.md](RELEASE.md) for maintainers.

## Licence

[MIT](LICENSE). Third-party components keep their own licences: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
