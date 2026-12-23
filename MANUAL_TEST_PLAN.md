# Manual test plan

Everything here is **PENDING MANUAL VALIDATION**. Write the date, Windows build, devices and version next to a result; an empty
cell is not a pass. The scenarios of the speech and headset triggers in [TEST_PLAN.md](TEST_PLAN.md) apply to the new application too.

Before you start: note your volume levels. If something stays muted, see [RECOVERY_GUIDE.md](RECOVERY_GUIDE.md).

## The new application

| # | Steps | Expected | Result |
|---|---|---|---|
| A1 | Play music, turn automatic muting on, speak | music stops; returns about 1.2 s after you finish, same volume | |
| A2 | Tray: every menu entry and double-click | each does what it says | |
| A3 | Every global shortcut on real keys | works; a conflict is reported | |
| A4 | End the process in Task Manager while muted | audio returns within 1 s | |
| A5 | Sleep, sign-out, switch user while muted | audio is not left muted | |
| A6 | Start a second copy | the window of the first opens | |
| A7 | Enable start with Windows, sign in again | tray icon, no window | |
| A8 | Scaling 150 %, two monitors, high contrast, keyboard only, Narrator | usable, everything named | |

## Rules and games

| # | Steps | Expected | Result |
|---|---|---|---|
| R1 | Spotify "Lower to a level", speak | only Spotify gets quieter and returns to its own level | |
| R2 | A rule "Suspend" for `StarCraft*`, start the game, speak | nothing changes; works again after the game closes | |
| R3 | A program that opens a second sound session | both follow the rule | |
| R4 | Microsoft Teams call | EvoMute does not mute; the other side is audible | |
| R5 | Discord voice chat | as R4 | |
| R6 | StarCraft voice chat | the other players are audible | |

## Headsets (Soundcore and any other you have)

Do not expect EvoMute to change the Bluetooth profile; Windows does that when a program opens the headset microphone.

| # | Steps | Expected | Result |
|---|---|---|---|
| H1 | Music in stereo (A2DP), another microphone, speak | full quality, muted while speaking | |
| H2 | Headset microphone selected (Hands-Free) | quality drops as documented; muting still works | |
| H3 | Trigger "the headset microphone is in use", dictate | silent until stereo is back | |
| H4 | External microphone while the headset plays | no drop in quality | |
| H5 | Change the output while muted | the new one is muted too; both restored | |
| H6 | Switch the headset off while muted, then on | nothing stays muted | |
| H7 | Reconnect and repeat H1 | works without restarting EvoMute | |
| H8 | Voice message or call in a messenger | the other side is audible | |

## Time and platforms

| # | Steps | Expected | Result |
|---|---|---|---|
| T1 | `pwsh scripts/soak-test.ps1 -Hours 24` with the program running | no growth of memory or handles | |
| T2 | Windows 10 22H2 x64: install, A1, update | works | |
| T3 | Windows on ARM64 hardware: install, A1, update | works | |
| T4 | Installer and SmartScreen, started from Explorer | installs without administrator rights | |
