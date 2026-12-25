# Microsoft Store Packaging & Submission Guide (EvoMute 3.1.0)

EvoMute includes a ready-to-build **MSIX** packaging setup (`packaging/msix/AppxManifest.template.xml`, `scripts/make-store-assets.ps1`, and `scripts/pack-msix.ps1`) alongside the standard Velopack installer.

## Build locally

```powershell
# Generate Store PNG visual assets (if not already present)
pwsh scripts/make-store-assets.ps1

# Build unsigned MSIX package (x64 or arm64); Store re-signs automatically after certification
pwsh scripts/pack-msix.ps1 -Arch x64
pwsh scripts/pack-msix.ps1 -Arch arm64
```

What `pack-msix.ps1` does:
- Builds `EvoMute.App.Wpf` self-contained in `Release` with **`EvoMuteUpdateRepository=` (empty)** so the Store build never checks GitHub Releases (Microsoft Store manages updates).
- Stamps a valid 4-part MSIX version (`Major.Minor.Build.Revision`, e.g., `3.1.0.0`).
- Declares `rescap:runFullTrust`, `DeviceCapability Name="microphone"`, and `desktop:StartupTask` (`Enabled="false"`).
- Includes `LICENSE`, `PRIVACY.md`, `RECOVERY_GUIDE.md`, and `THIRD_PARTY_NOTICES.txt`.
- Packs the package with `makeappx.exe` from Windows Kits 10 into `artifacts/msix/EvoMute-<version>-win-<arch>.msix`.

## Before submitting to Microsoft Partner Center

1. **Reserve the app name** in Microsoft Partner Center and copy the exact values for:
   - `Identity Name` → `-IdentityName`
   - `Publisher` (`CN=...`) → `-Publisher`
   - `PublisherDisplayName` → `-PublisherDisplayName`
2. **Rebuild with Partner Center identity values:**
   ```powershell
   pwsh scripts/pack-msix.ps1 -Arch x64 -IdentityName "<Name>" -Publisher "<CN=...>" -PublisherDisplayName "<DisplayName>"
   ```
3. **Run Windows App Certification Kit (`appcert.exe`)** on a clean Windows machine after signing with a local test cert (or directly during Partner Center upload).
4. **Provide required Store listing metadata:**
   - Public Privacy Policy URL: `https://github.com/krzysztofautomatyk/EvoMute/blob/main/PRIVACY.md`
   - Store descriptions (EN/PL), support URL (`https://github.com/krzysztofautomatyk/EvoMute/issues`), IARC age rating questionnaire, and screenshots from `assets/screenshots/`.
   - Justification for `runFullTrust`: required for Win32/WASAPI Core Audio session mute, ducking, global hotkeys, and crash-recovery watchdog.
5. **Known Store note on uninstall & recovery journal:** if a user uninstalls while audio is muted, Store MSIX removes package-local data. Run `Restore audio` before uninstalling or keep `recovery.json` recovery guidance visible in `RECOVERY_GUIDE.md`.
