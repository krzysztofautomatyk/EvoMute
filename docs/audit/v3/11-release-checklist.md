# 11 — Release Checklist (EvoMute 3.0.0)

## Gotowe i zweryfikowane lokalnie

- [x] Kopia bezpieczeństwa baseline (`backup/pre-audit-v3` → `442e4d0`).
- [x] `dotnet restore EvoMute.slnx --locked-mode` (`PASS`).
- [x] `dotnet format whitespace EvoMute.slnx --verify-no-changes --no-restore` (`PASS`).
- [x] `dotnet test EvoMute.slnx --configuration Release --no-restore` (`525 PASS / 0 FAIL / 1 SKIP`, 0 ostrzeżeń).
- [x] Testy mutacyjne 3/3 zabite.
- [x] `dotnet list EvoMute.slnx package --vulnerable --include-transitive` (0 podatności).
- [x] `dotnet list EvoMute.slnx package --deprecated --include-transitive` (0 przestarzałych).
- [x] `scripts/compliance.ps1`: 9/9 licencji MIT OK, `EvoMute-3.0.0.sbom.cdx.json` poprawny, 0 mojibake.
- [x] `scripts/publish.ps1`: 16/16 artefaktów `x64`/`arm64` zbudowanych w 76,3 s (po poprawce `NU1004`).
- [x] `scripts/verify-release.ps1 -RequireSignature`: fail-closed (`EXIT=1` bez klucza publicznego).
- [x] `scripts/verify-release.ps1 -RequireSignature -AllowUnsigned`: `PASS` (`EXIT=0`, po poprawce regex UTF-8 w PS 7).
- [x] `scripts/smoke-test.ps1` na `EvoMute-3.0.0-Portable-win-x64.zip`: `PASS`.
- [x] `scripts/crash-test.ps1` na realnym wyjściu `LG TV SSCR2`: **15/15 PASS**.
- [x] `SECURITY.md`, `PRIVACY.md` (EN+PL), `THIRD_PARTY_NOTICES.md`, `README.md`, `README.pl.md`, `CHANGELOG.md` uzgodnione z kodem.
- [x] `.github/workflows/{ci,release,verify-release}.yml` utwardzone (`persist-credentials: false`, timeouty, JSON audit).
- [x] `.github/dependabot.yml` dodany (`github-actions` + `nuget`).
- [x] Usunięto tymczasowy katalog `artifacts/`; repozytorium jest czyste.

## Wymagane przed publicznym wydaniem stabilnym (akcje właściciela / sprzętu)

- [ ] Wygenerować klucz ECDSA P-256 offline i ustawić `EvoMuteUpdatePublicKey` w `Directory.Build.props`.
- [ ] Uzyskać certyfikat Authenticode / Azure Trusted Signing i włączyć podpisywanie w `pack-velopack.ps1`.
- [ ] Zscalić `modernization/evomute-3` do `main` i uruchomić pierwszy pełny przebieg `.github/workflows/release.yml` (draft + podpis + publikacja + `verify-release.yml`).
- [ ] Przeprowadzić testy sprzętowe z `MANUAL_TEST_PLAN.md`: mikrofon, słuchawki Bluetooth (A2DP↔HFP), Teams/Zoom/Discord, YouTube/Spotify, StarCraft, USB hotplug, realny sleep/hibernacja.
- [ ] Przeprowadzić `scripts/soak-test.ps1 -Hours 24` na fizycznej stacji roboczej.
- [ ] Przeprowadzić ręczny test Narrator/NVDA, Windows High Contrast, 125–200% DPI na dwóch monitorach i globalnych skrótów klawiszowych.
- [ ] Zweryfikować instalację, upgrade i rollback na czystych VM Windows 10 22H2 oraz Windows 11 (i opcjonalnie ARM64).
- [ ] (Opcjonalnie) Zaktualizować wiersz o `rollback.sha256` w `UPDATE_SECURITY.md` i dodać notę licencyjną dla `tests/EvoMute.IntegrationTests/Data/silero-test.wav`.
- [ ] (Dla Microsoft Store) Zdecydować: MSIX + `StartupTask` + `appcert.exe` albo statyczny nieprzekierowujący HTTPS URL dla podpisanego EXE.
