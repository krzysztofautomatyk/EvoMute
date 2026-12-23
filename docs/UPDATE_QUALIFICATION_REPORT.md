# Update qualification report

2026-12-23, Windows 11 Pro 10.0.22631, x64, .NET SDK 11.0.100, Velopack and vpk 1.2.161 (MIT).

**Scope.** A local feed in a folder, unsigned packages, one computer. Nothing was published. This is **no evidence that
updating from GitHub Releases works**. The processes were started from the development tool (the Claude desktop app), which can
give a private view of AppData and the registry; an installation started from Explorer is NOT VERIFIED.

**Isolation.** Package id `EvoMuteTest`, its own data folder `%LOCALAPPDATA%\EvoMuteTest.Data` and instance name, automatic muting
turned off, so no audio was changed. The test installation was removed afterwards.

## Cycle of specification section 36, installed application, driven through UI Automation

| Step | Result |
|---|---|
| Silent install of 2.0.0-test.1 into `%LOCALAPPDATA%\EvoMuteTest` | passed; data folder separate |
| Settings with a `StarCraft*` suspend rule, a Duck rule, an own profile, an own icon | written into the data folder before the first start, not entered by hand |
| 2.0.0-test.2 offered through the folder feed; found; shown in the window | passed; tray balloon NOT VERIFIED |
| Download (88.5 MB) and verification | passed |
| Automation stopped, audio confirmed restored, install, restart | passed, about 5 s from click to the new version running; no audio was muted at the time |
| New version, rules, profile, own icon (seen in the window), channel | passed |
| Health check | passed, 16 s after the start |
| Restore the previous version from the window | passed: test.2 to test.1, test.2 not offered again |
| A version that throws at start (test.3, built with `-Define EVOMUTE_CRASH_TEST`) | passed: two failed starts, the third went back to test.2 by itself; history "rolled back", journal absent |
| Uninstall, application running and not running | passed: program folder, shortcut and uninstall entry gone, no process left; data folder kept |
| Package for ARM64 | built only; NOT VERIFIED on ARM64 hardware |

## Cases without an installation (automated tests)

| Case | How | Result |
|---|---|---|
| Damaged package; file swapped after download | real Velopack library, folder feed | refused; the swapped file is removed |
| Other processor's feed, other program's package, older version | same | nothing offered, or refused |
| No connection, HTTP 403, 404, 429, 5xx | names of the exceptions and coordinator with a fake source; no real server | passed |
| Cancelled download, second download at the same time | coordinator with a fake source | passed |
| Audio cannot be restored; installer cannot start | coordinator with a fake host | nothing installed, application resumes |
| Update while muted | coordinator of the application with simulated devices | audio restored first; refused if the muted device is gone |
| No automatic downgrade, no beta on stable | coordinator with a fake source | passed |

## NOT VERIFIED

* GitHub Releases: no repository exists; the build has none configured, so a released copy would not look for updates.
* Disk full, missing permissions, locked files, power loss during installation, a failed settings migration.
* A real update while audio is muted, or with a call or a game running.
* `Setup.exe` with its window (not silent), SmartScreen, antivirus, upgrade by running a newer `Setup.exe` over a running copy.
* Install when idle and automatic download in the installed application (tested with a fake source only).
* The portable zip: the application treats it as unable to update itself; this was not tried.
* A version that fails before `Main` reaches the health check (missing files) is not rolled back by design.

## Defects found by this qualification and fixed

1. The application crashed at every start: Velopack was asked for its paths before it ran. No unit test saw it.
2. Every delta update was refused. The rebuilt package cannot be compared with the hash of the release and Velopack does not
   check it either, so deltas are off.
3. No previous version was kept: downloading removes the installed package. It is now kept before the download.
4. Reading `update.json` while it was replaced returned an empty state, which could erase the history and skipped versions.
5. A rollback by the user was missing from the history.

## Security

Packages are not signed: no Authenticode certificate, no signature of the release list. SHA-256 from the same feed protects
against damage, not against whoever controls the feed or the GitHub account. SmartScreen will warn. Before unattended
installation is offered by default, signing (vpk `--signParams`/`--signTemplate`) and, for a public repository, GitHub artifact
attestations should be decided; nothing was bought and no key was made. No token or secret is in the application.

## Installations of earlier builds

The Velopack package has its own folder and uninstall entry. An installation made with the Inno installer (WinForms) stays
next to it: only one of the two runs, the new one rewrites the autostart value, and uninstalling the old one afterwards removes
that value until the new application starts again. Remove the old one first.
