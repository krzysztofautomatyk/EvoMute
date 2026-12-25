# Changelog

## 3.6.0

### Changed

- Redesigned the Profiles page so every profile's state and configuration are visible at a glance:
  - Added a concise introduction at the top explaining that profiles store separate settings and that changes on other tabs always apply to the active profile.
  - Added icons (`Game`, `Work`, `Meetings`, `Streaming`, `Profiles`) and honest status subtitles on profile cards (unused built-in profiles clearly show *Same as Default (not customised)*).
  - Added a compact **Profile settings** summary block in the selected profile card showing trigger, muting mode (with ducking percentage and media pause status), resolved microphone and output devices, call protection, and enabled application rules count.
  - Promoted the **Activate** button to primary style, added quick-edit links (*Automation*, *Devices*, *Applications*) for the active profile, and allowed committing activating programs with `Enter`.
- Added an **Editing profile: {name}** bar with a **Change profile** link at the top of the **Automation** and **Devices** pages, matching **Applications**.
- Added `ProfileSettings.ValueEquals`, `ProfileConfigurationState`, and `AppSettings.GetConfigurationState` in `EvoMute.Core` with unit and WPF ViewModel tests and updated approved visual baselines.

## 3.1.0

### Added

- Microsoft Store / MSIX packaging pipeline (`packaging/msix/AppxManifest.template.xml`, `scripts/make-store-assets.ps1`,
  `scripts/pack-msix.ps1`, and `docs/MICROSOFT_STORE.md`) with Store-managed updates (external updater disabled) and
  `windows.startupTask` declaration.
- Independent v3 production readiness audit reports in `docs/audit/v3/`.

### Fixed

- Single-job ephemeral runner flow in `scripts/setup-runner.ps1 -ForOneRelease`, matching the release workflow where the
  privileged `draft` job runs on `windows-latest`.
- Multi-RID locked restore in `scripts/pack-velopack.ps1` and ASCII regex escapes in `scripts/verify-release.ps1` for
  PowerShell 7 compatibility.
- Updated `UPDATE_SECURITY.md` rollback integrity table entry to reflect `rollback.sha256` verification.

## 3.0.0

### Added

- A new interface: dark, light and contrast themes, new icons and logo, and an overview that says in words what the automation
  does, what it waits for and what helps when something is wrong.
- The operating mode can be chosen on the overview: while dictating, whenever you speak, or while a Bluetooth microphone is used.
- The first start asks when to mute and which devices to use, lets you test it, and can be skipped or run again from Settings.
- Applications show the name their maker gave them; the filter "Protected"; a hint when the list is empty.
- The event history shows cause and duration and can be filtered.
- "About" opens the guide, the privacy policy, the list of changes and the form for problems in your browser.
- Windows' "Text size" is followed, and small windows keep every page within reach.

### Changed

- All pages are always there. Shortcuts, diagnostics, updates and about are inside Settings; the finer settings are under
  "Advanced settings" on the page they belong to.
- The accent colour is EvoMute's violet unless you choose another. For the colour of Windows choose "Like Windows".
- "Exclude" is now called "Protect the sound". Rules, profiles and settings are kept.
- Removing the rules of several applications at once asks first.

### Fixed

- Leaving the program while Windows does not answer could keep it from ending, and the sound muted.
- Sound that an earlier run left muted on a device that is not connected is now also restored when the program was closed again
  in the meantime.
- The diagnostic report removes user names with letters such as "ł" from the settings too.
- Hardened Core Audio COM/handle lifetime, VAD `NaN`/`Infinity` input/output handling, cross-device session ownership tracking,
  coarse non-Bluetooth volume rounding tolerance, recovery journal rollback on write failure, and media resume on shutdown.
- Hardened watchdog restart backoff, single-instance handle cleanup, hang recovery clock handling, and non-blocking background GC
  working-set trimming (re-enabling concurrent GC and tiered PGO).
- Hardened UI chrome, layered `Escape` handling, keyboard and screen-reader accessibility, non-text contrast (≥3:1), DPI pixel
  snapping, `ShortcutsPage` recording behavior, and Polish culture formatting/runtime language switching.
- Tightened security and supply chain: `System32` DLL search paths on P/Invokes, strict hotkey parsing, diagnostic redaction of
  forward-slash paths and domains, P-256 curve validation and post-prepare re-verification of signed updates, SHA-256 integrity
  manifest for rollback packages, ReDoS regex timeouts, and strict SBOM/license/release verification.

## 2.5.0

### Added

- When a browser records, EvoMute asks whether it is a call. Answer yes (the message or the tray menu) and it does not mute
  while the browser records. The question can be turned off.
- "Fit to my voice" listens for 5 seconds and sets the level below which sounds are ignored.
- The first start asks three things: which microphone, what happens with its sound, and when to mute.
- A button to the Windows microphone settings when access is denied.
- With loudspeakers, four mutes right after each other stop automatic muting for two minutes, and the program says why.
- With "Windows default" chosen, EvoMute follows the microphone that the recording program uses.
- Releases can be signed. A build that carries a public key installs only releases signed with it; no key exists yet, so
  nothing changes for now.

### Changed

- Applications, profiles, shortcuts and diagnostics show only with "Advanced settings" turned on.
- Ctrl+Alt with A, C, E, L, N, O, S, X or Z is no longer accepted as a shortcut: these type letters with AltGr. A shortcut
  saved with such keys has to be set again. Keys that cannot be a shortcut are now said to be so.
- Clearer texts for the states and the on/off switch.
- A few seconds after the window closes its memory is given back to Windows. Measured on one computer: working set 6 to
  19 MB instead of 190 MB, private memory about 70 MB instead of 97 MB.
- The classic WinForms application and its Inno Setup installer were removed.
- In the tray the program no longer loads Windows Presentation Foundation and the themes; the first window does. Measured
  on one computer, minimised start, no microphone connected: working set 91 MB instead of 119 MB, private memory 31 MB
  instead of 43 MB.

### Fixed

- Audio left muted by an earlier run is restored before anything else at start.
- A failure while starting no longer leaves automatic muting switched off.
- When the program stops responding for 20 seconds, the audio is restored and the program starts again.
- The first start happens once. Until a setting was changed there was no settings file, so every start counted as the
  first one: the window opened at every sign-in, and its level meter opened the microphone, which switches a Bluetooth
  headset from music to call mode.

## 2.4.2

### Fixed

- A test copy (`EvoMuteTest`) no longer starts with Windows. A forgotten one ran next to the installed program after every
  sign-in and muted a second time. Uninstall an existing one in the Windows settings.

## 2.4.1

No changes in the program. This version was published to check that updating from 2.4.0 works.

## 2.4.0

2.3.0 was built but not published; its changes are included here.

### Added

- "Pause players while muted" (off by default): music and video shown in the Windows media controls pause while you
  speak and resume afterwards.

### Fixed

- Audio is restored after a crash also when the muted application or device comes back only later.
- A closed application no longer blocks installing an update.
- "Restore defaults" says that it deletes your profiles and application rules.
- A version that fails at start after an update is rolled back.
- A locked or newer settings file no longer resets all settings.
- `--restore` and the watchdog no longer change the audio at the same time; `--restore` returns 1 if it could not start.
- A mute requested while the recovery journal is locked is applied a moment later instead of being lost.
- A player that does not answer no longer keeps the others from being paused or resumed.
- One unreadable entry in a list, such as an application rule, no longer resets all settings.
- The downloaded package is verified again before it is installed.
- Shortcut boxes keep the focus; keys such as Alt+F4 or Ctrl+C are refused.
- Typed text is saved when the window closes; screen readers hear status changes.
- The microphone is released while the window is minimized.

## 2.2.0

- No changes in how the application works; a newer version than 2.1.0 to update to.

## 2.1.0

Added
- Application rules: mute, lower to a level, lower relative to its volume, exclude, or suspend EvoMute while the program runs.
  Excluded applications of earlier versions become rules and are now honoured in every muting mode.
- A WPF application (not yet shipped) with an Applications screen for these rules.
- Profiles with their own settings and rules, activated by hand or by a running program, with export and import; a Profiles
  screen and tray menu in the WPF application.

- Global shortcuts to pause, to restore audio at once, to switch profiles and to open EvoMute, with conflicts shown.
- In the WPF application: a side bar with an Overview, light, dark and system themes, an accent color, application icons.

- In the WPF application: installation and updates with Velopack, stable and beta channels, an Updates screen, restoring the
  previous version and going back by itself when a new version does not start.

- Sorting, filters, group actions, program status and details on the Applications screen.
- Names of installers, portable zips and packages contain the version.
- "Check for updates" always ends with a message, also when this copy cannot update itself.
- A release pipeline for x64 and ARM64 with GitHub Actions (not yet run), SBOM and checksums; MIT licence.

Changed
- The application may use the network, for updates only.
- A new logo and tray icons, one outline for each state.
- VoiceMute is now EvoMute. Settings, translations and the recovery journal of VoiceMute 1.x are taken over at the first start.

Fixed
- The output could stay muted for good if Windows refused to unmute it at the start of a fade.
- A refused volume change while muting again could replace your original volume with the faded one.
- A mute you set yourself, after unmuting during speech, was undone at the end.

## 1.4.0

Added
- VoiceMute does nothing during calls in Teams, Zoom, Discord and similar programs. The list can be changed under "Advanced".
- A warning when the output is a loudspeaker, and a message after 10 minutes of silence caused by an open headset microphone.
- "Advanced" hides the tuning options. An icon of its own shows that VoiceMute is ready. English instructions.

Changed
- Problems are reported by a notification unless you turn that off.

Fixed
- "Restore audio" was undone by the next word. It now lasts until you pause.
- "Mute now" during call mode ended with the call, and "Test muting" ended the mute of the call.
- A headset is recognised in call mode even if VoiceMute starts during a call, once it has been seen in music mode.
- Lowered volume could stay low on Bluetooth headsets with coarse volume steps.
- In "Selected applications", a second process of a muted application could stay muted, and a leftover entry could undo your own mute.
- Waking the computer could reactivate VoiceMute for a user who had switched away.
- After an internal error in call mode, muting did not resume until the next call.

## 1.3.0

Fixed
- With "the headset is in call mode (HFP)" the sound came back while the headset was still in call mode. It now returns only when the
  headset is really back in music mode (A2DP).

Added
- The log names every opening and release of the microphone, the recording program, every profile change and its delay.

## 1.2.0

Added
- "Mute when the headset is in call mode (HFP)" as an alternative to speech detection. Audio is muted for as long as an application
  uses the microphone of a Bluetooth headset. VoiceMute itself does not open the microphone.

## 1.1.0

Fixed
- Music was interrupted by faint sounds nobody noticed. Two uncertain frames (64 ms) at a probability of 0.35 were enough. The
  threshold is now 0.5, uncertain sound needs twice the time, and anything below -60 dB is ignored.
- A restore that Windows refused, for example while a Bluetooth headset switched profile, was not tried again.
- A failing output or application closed the microphone and restored the sound in the middle of speech.
- A late error of a replaced microphone closed the new one. Repeated failures now wait 3, 6, 12 and 30 s.
- Bluetooth outputs are restored without a fade, because their coarse volume steps could leave the volume too low.
- Listening resumes after a cancelled sign-out and stops when Windows switches to another user.
- "Lower the volume" started at 0 %. The settings window no longer jumps when a message appears.

Added
- Recent mutes with time, duration, speech probability and level in the settings window.
- Complete event log (up to 10 MB) and "Save diagnostic report", with user and computer name removed.
- "Listen only while another application uses a microphone": no mutes outside dictation, and full Bluetooth quality until then.
- Further languages as JSON files. Polish and English are built in.
