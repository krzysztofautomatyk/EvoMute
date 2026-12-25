# 10 — Gotowość do Microsoft Store i dystrybucji komercyjnej

Na podstawie aktualnej oficjalnej dokumentacji Microsoft Store dla aplikacji Win32 porównano dwie ścieżki publikacji.

## Porównanie ścieżek: Win32 EXE vs MSIX

| Wymóg | Ścieżka Win32 EXE (`Setup.exe` Velopack) | Ścieżka MSIX (rekomendowana dla v3.1+) |
|---|---|---|
| Podpis kodu | **Obowiązkowy certyfikat CA Authenticode** (nie self-signed; EV/OV lub Azure Trusted Signing) | Store automatycznie **ponownie podpisuje** pakiet po certyfikacji |
| Hosting instalatora | Wymagany **bezpośredni, wersjonowany adres HTTPS bez przekierowań 302** (GitHub Releases używa 302 — **nie spełnia wymogu**) | Pakiet wgrywany bezpośrednio do Partner Center |
| Cicha instalacja | Obsługiwana (`--silent`), brak stub installerów | Natywnie zarządzana przez Windows AppX |
| Autostart | `HKCU\...\Run\EvoMute` (wymaga uwagi w kontekście zasad Store) | Natywny `StartupTask` w manifeście |
| Aktualizator | Wbudowany Velopack (`Update.exe`) — wymaga klucza ECDSA P-256 i jawnego opisu | Zarządzany przez Microsoft Store (wyłączenie `EvoMuteUpdateRepository` w wydaniu Store) |
| WACK (`appcert.exe`) | Ograniczony zakres | **Obowiązkowy** przed zgłoszeniem (narzędzie dostępne lokalnie w Windows Kits `10.0.26100.0`) |
| Polityka prywatności | **Wymagana** (publiczny URL do `PRIVACY.md`) | **Wymagana** (publiczny URL do `PRIVACY.md`) |

## Aktualny stan artefaktów dystrybucyjnych (`artifacts/release`, `4fba790`)

Zbudowano i zweryfikowano wszystkie **16 artefaktów** w **76,3 s**:

- `EvoMute-3.0.0-Setup-win-x64.exe` (101 290 753 B) / `arm64` (93 802 790 B)
- `EvoMute-3.0.0-Portable-win-x64.zip` (93 744 430 B) / `arm64` (87 862 610 B)
- 4 pakiety `EvoMuteApp-3.0.0-win-{x64,arm64}-{stable,beta}-full.nupkg`
- 4 feedy `releases.win-{x64,arm64}-{stable,beta}.json`
- `EvoMute-3.0.0.sbom.cdx.json` (14 100 B)
- `THIRD-PARTY-NOTICES.txt` (807 938 B)
- `RELEASE_NOTES.md` (2 684 B)
- `SHA256SUMS.txt` (1 485 B — kompletny dla wszystkich plików)

## Co musi wykonać właściciel przed zgłoszeniem

1. **Klucz podpisu wydań (GitHub / Velopack):** `dotnet run --project tools/EvoMute.Sign -- new-key <outside-repo>.pem` → wpisać klucz publiczny do `EvoMuteUpdatePublicKey` w `Directory.Build.props`.
2. **Authenticode / Azure Trusted Signing:** skonfigurować `EVOMUTE_SIGN_PARAMS` lub `EVOMUTE_AZURE_SIGN_FILE` dla `scripts/pack-velopack.ps1` (eliminuje ostrzeżenia SmartScreen i odblokowuje ścieżkę EXE).
3. **Wybór ścieżki Store:**
   - **EXE:** wystawić nieprzekierowujący statyczny HTTPS host (np. Azure Blob/Cloudflare R2/S3) z wersjonowanym `Setup.exe`.
   - **MSIX (zalecane):** dodać projekt `EvoMute.Package.wapproj` lub konfigurację `makeappx.exe`, `StartupTask`, zestaw ikon Store (Square44x44, Square150x150, Wide310x150, StoreLogo), wyłączyć self-updater w buildzie Store oraz uruchomić `appcert.exe` (Windows App Certification Kit).
4. **Winget:** po publikacji podpisanej wersji wygenerować manifest przez `pwsh scripts/winget-manifest.ps1 -Version 3.0.0` (domyślnie x64; ARM64 przez `-IncludeArm64`) i przejść `winget validate`.
5. **Nie publikowano niczego zdalnie** ani nie użyto płatnych usług — zgodnie z ograniczeniami audytu.
