# Microsoft Store: readiness of 3.0

2026-12-25, against the pages of learn.microsoft.com listed below. **NO-GO today on both routes.** Nothing was submitted.

| Requirement | Installer (EXE) listed in the Store | MSIX package |
|---|---|---|
| Certificate | **Missing.** Installer and every program file must be signed by a CA of the Microsoft Trusted Root Program [1][2]. `pack-velopack.ps1` can sign | the Store signs [3] |
| Package, silent installation | `--silent` exists; exit codes and the start after a silent installation NOT VERIFIED | **Missing:** manifest and packaging project |
| Hosting | fixed, versioned HTTPS address of a file that never changes [2]; redirects of GitHub releases NOT VERIFIED | Microsoft |
| Updates | the program may update itself [3]; each version is submitted too | the Store updates; Velopack has to be off |
| Start with Windows | works as it is | **Missing:** `StartupTask` instead of the `Run` key [4][5] |
| Uninstall | keeps `%LOCALAPPDATA%\EvoMute` on purpose; certification looks for leftovers [6] | the data goes with the package, the recovery journal too: a device could stay muted, needs a design |
| Microphone | no declaration needed | `runFullTrust` approval, `microphone` recommended [7] |
| Privacy policy | `PRIVACY.md` has a public address and is up to date | the same, with the differences |
| Age rating, description, support address | owner fills in the questionnaire; texts exist in both languages | the same |
| Pictures | the captures of `scripts/capture-ui.ps1`; the drafts of the design pack must not be used | the same |

**Recommendation:** do not tie 3.0 to the Store. The installer route needs the least: a certificate, which also ends the SmartScreen
warning of the ordinary download, then a test of silent installation and removal.

[1] https://learn.microsoft.com/en-us/windows/apps/publish/store-policies
[2] https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/app-package-requirements
[3] https://learn.microsoft.com/en-us/windows/apps/distribute-through-store/how-to-distribute-your-win32-app-through-microsoft-store
[4] https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes
[5] https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.startuptask
[6] https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/app-certification-process
[7] https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations
