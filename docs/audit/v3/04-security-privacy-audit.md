# 04 — Audyt bezpieczeństwa, prywatności i licencji

## Model zagrożeń (Threat Model)

- **Powierzchnia ataku:** aktualizator (`EvoMute.Updates.Velopack`), parsowanie lokalnych plików konfiguracyjnych/tłumaczeń/ikon, skróty globalne i okno komunikatów Win32, P/Invoke i ładowanie DLL, raport diagnostyczny, IPC przez nazwane zdarzenia `Local\EvoMute.*`, łańcuch dostaw NuGet/Velopack/ONNX.
- **Zasada least privilege:** jawny manifest `<trustInfo>` z `asInvoker` i `uiAccess="false"` (`src/EvoMute.App.Wpf/app.manifest`). Instalator Velopack działa per-user i nie wymaga podnoszenia uprawnień.
- **Prywatność audio:** próbki mikrofonu są przetwarzane wyłącznie w pamięci RAM i natychmiast odrzucane; ONNX Runtime ma wyłączone zdarzenia ETW (`DisableTelemetryEvents()`).
- **Izolacja sieciowa:** jedyny kod sieciowy znajduje się w `src/EvoMute.Updates.Velopack` (wymuszone testem `CoordinatorTests.Only_the_update_adapter_contains_network_code`).

## Ustalenia bezpieczeństwa i prywatności

| ID | Severity | Lokalizacja | Problem | Rozwiązanie | Status |
|---|---|---|---|---|---|
| SEC-001 | **P0** | `Directory.Build.props` | `EvoMuteUpdatePublicKey` jest puste — wydane kompilacje akceptowałyby niepodpisane aktualizacje z repozytorium GitHub. | Kod weryfikacji jest kompletny i pokryty testami; `verify-release.ps1 -RequireSignature` blokuje wydanie (exit 1) bez `-AllowUnsigned`. Wymaga działania właściciela: wygenerowanie klucza ECDSA P-256 offline. | **OPEN (External Blocker)** |
| SEC-002 | P1 | `src/EvoMute.Updates/ReleaseSignature.cs` | Brak weryfikacji krzywej P-256 oraz pełnego zużycia bajtów przy parsowaniu podpisu/klucza. | Jawna walidacja krzywej NIST P-256 i sprawdzenie pełnego zużycia bajtów; test odrzucający krzywe spoza P-256. | FIXED (`fc79718`, `9230c74`) |
| SEC-003 | P1 | `src/EvoMute.Updates/UpdateCoordinator.cs` | Okno TOCTOU: re-weryfikacja podpisu następowała przed `PrepareAsync`; `InstallWhenIdle` nie było bramkowane przez `VerifiesPublisher`. | Przeniesienie re-weryfikacji po `PrepareAsync`; `InstallWhenIdle` zablokowane gdy `!backend.VerifiesPublisher`. | FIXED (`fc79718`, `9230c74`) |
| SEC-004 | P1 | `src/EvoMute.Updates.Velopack/VelopackBackend.cs`, `tools/EvoMute.Sign/Program.cs` | Brak twardej walidacji HTTPS URL repozytorium, ścieżek `SafePackagePath` (path traversal) i integralności pakietów w `rollback/`. | Wymuszenie HTTPS URL, strażnik traversal, manifest `rollback.sha256` poza `rollback/`, bezpieczne pomijanie uszkodzonych `.nupkg`; walidacja ścieżek, `Size` i `\0` w `EvoMute.Sign`. | FIXED (`fc79718`, `9230c74`) |
| SEC-005 | P1 | `SystemIntegration.cs`, `CoreAudioInterop.cs`, `TrayIcons.cs`, `MainWindow.xaml.cs` | Brak `[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]` na części P/Invoke (ryzyko DLL hijacking) i brak `SetLastError = true`. | Dodano `System32` search paths i `SetLastError = true`; `HWND_MESSAGE` (`-3`) i sprawdzanie zakresu `WParam`. | FIXED (`2be4963`, `fc79718`) |
| SEC-006 | P1 | `src/EvoMute.Infrastructure/SystemIntegration.cs` | `Hotkey.TryParse` pozwalał na obejście przez przecinki w nazwie flag enum. | Restrykcyjna walidacja `All(char.IsAsciiLetterOrDigit)` + `Enum.IsDefined`. | FIXED (`fc79718`, `9230c74`) |
| SEC-007 | P1 | `src/EvoMute.Core/ApplicationRules.cs`, `Settings.cs` | Ryzyko ReDoS w regułach dopasowania wzorców; niesanityzowany `EVOMUTE_INSTANCE`. | Timeout 200 ms z obsługą `RegexMatchTimeoutException`; sanityzacja `AppPaths.NameOfInstance` do `[A-Za-z0-9_-]` (maks. 64). | FIXED (`2be4963`, `9230c74`) |
| SEC-008 | P1 | `src/EvoMute.App.Wpf/WindowsServices.cs`, `ProgramIcons.cs` | Uruchamianie `explorer.exe` przez `PATH` bez walidacji argumentów; brak ochrony przed bombą dekompresyjną WIC. | Pełna ścieżka `%WINDIR%\explorer.exe` + check `"` + `TryStart`; walidacja ścieżki w `OpenFolder`; limit WIC `4096×4096` / 16 MP; `Process.Dispose()` w `finally`. | FIXED (`fc79718`, `9230c74`) |
| SEC-009 | P1 | `src/EvoMute.Infrastructure/DiagnosticReport.cs` | Niekompletna redakcja ścieżek z ukośnikiem `/`, nazwy domeny i krótkich (1–2 znakowych) nazw użytkownika w kontekście ścieżki; brak `update.json` w zip. | Atomowy zapis zip, odczyt ze współdzieleniem, dołączenie `update.json`, redakcja `/` + domeny + krótkich nazw, izolacja błędów per sekcja. | FIXED (`fc79718`, `9230c74`) |
| SEC-010 | P1 | `scripts/verify-release.ps1`, `.github/workflows/*.yml` | Brak fail-closed bez klucza publicznego, niepełna walidacja `SHA256SUMS.txt`/SBOM/UTF-8, brak `persist-credentials: false`, brak `dependabot.yml`. | Naprawione i zweryfikowane na żywo (`GATE1_EXIT=1`, `GATE2_EXIT=0`), naprawiono parsowanie regex UTF-8 w PS 7 (`4fba790`), dodano `.github/dependabot.yml`. | FIXED (`c88949c`, `4fba790`) |
| SEC-011 | P1 | Binaria PE (`Setup.exe`, `Update.exe`, `EvoMute.Wpf.exe`, DLL) | Brak podpisu Authenticode / Azure Trusted Signing. | Wymaga certyfikatu CA właściciela projektu. | **OPEN (External Blocker)** |
| PRIV-001 | P2 | `SECURITY.md`, `PRIVACY.md` | Niespójny wykaz plików lokalnych (`settings.json.bad`, `rollback.sha256`, `migrated-from-voicemute`, `Velopack.log`, `update.json` w raporcie diagnostycznym, metadane czasu w logach). | Zaktualizowano oba dokumenty (EN i PL) do pełnej zgodności z kodem. | FIXED (`c88949c`) |
| PRIV-002 | P2 | `UPDATE_SECURITY.md` | Wiersz w tabeli zagrożeń nadal wskazuje, że `rollback` nie jest sprawdzany pod kątem modyfikacji na dysku. | Do drobnej korekty w kolejnym PR (manifest `rollback.sha256` jest już zaimplementowany). | OPEN (P3) |

## Łańcuch dostaw i licencje

- **NuGet podatności (`dotnet list EvoMute.slnx package --vulnerable --include-transitive`):** **0 podatnych pakietów** we wszystkich 12 projektach.
- **NuGet przestarzałe (`dotnet list EvoMute.slnx package --deprecated --include-transitive`):** **0 przestarzałych pakietów** we wszystkich 12 projektach.
- **Model Silero VAD (`silero_vad_16k_op15.onnx`):** SHA-256 zweryfikowany w `compliance.ps1` i zgodny z `SECURITY.md` (`59892301a48e373121ff29ef512598b4e5ff7ebba1a461e05d490fb3c21b354b`, MIT).
- **Licencje pakietów wysyłanych (`scripts/compliance.ps1`):** wszystkie 9 pakietów przeszło listę dozwolonych (MIT).
- **SBOM (`EvoMute-3.0.0.sbom.cdx.json`, 14 100 B):** poprawny `metadata.component.bom-ref = EvoMute.App.Wpf@3.0.0`, oba komponenty `Microsoft.ML.OnnxRuntime*` mają uzupełnione `licenses` (`licenses=1`), brak znaków mojibake (`Mojibake count: 0`).
- **Korekta `THIRD_PARTY_NOTICES.md`:** ujawniono font `fluentsystemicons-regular.ttf` (MIT) osadzony w `Wpf.Ui.dll`, noty podkomponentów ONNX Runtime (Eigen MPL-2.0 / LLVM Apache-2.0) oraz `System.Speech` (dev-only w `EvoMute.Bench`).
- **Ograniczenia otwarte:**
  - `LIC-001` (P2): osadzone zależności Rust w binarnych `Setup.exe`/`Update.exe` pakietu `Velopack 1.2.161` nie są audytowane przez `compliance.ps1` (jawnie odnotowane w `THIRD_PARTY_NOTICES.md`).
  - `LIC-002` (P3): brak udokumentowanej proweniencji/licencji dla pliku testowego `tests/EvoMute.IntegrationTests/Data/silero-test.wav`.

## Zgodność z RODO (GDPR)

EvoMute przetwarza wyłącznie dane lokalne (dźwięk w RAM, konfiguracja i logi w `%LOCALAPPDATA%\EvoMute`), nie prowadzi kont, telemetrii ani nie wysyła raportów diagnostycznych. Jedyne połączenie sieciowe (opcjonalne) to sprawdzanie wydań na GitHub (który widzi IP użytkownika). **Nie deklarujemy formalnej certyfikacji prawnej GDPR** — dokumentacja prywatności (`PRIVACY.md`) rzetelnie opisuje faktyczny przepływ danych, retencję i sposób ich usunięcia.
