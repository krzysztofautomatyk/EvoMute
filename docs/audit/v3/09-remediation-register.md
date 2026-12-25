# 09 — Rejestr napraw i statusów (Remediation Register)

Podsumowanie wszystkich skonsolidowanych problemów z 6 niezależnych paneli eksperckich po deduplikacji.

| ID | Obszar | Severity | Lokalizacja | Opis skrótowy | Commit / Działanie | Status po weryfikacji |
|---|---|---|---|---|---|---|
| SEC-001 | Bezpieczeństwo | **P0** | `Directory.Build.props` | Puste `EvoMuteUpdatePublicKey` (niepodpisane aktualizacje) | Bramka fail-closed w `verify-release.ps1` (`GATE1_EXIT=1`); klucz wymaga wygenerowania offline przez właściciela | **OPEN (External Blocker)** |
| AUD-001..010 | Audio/VAD/Concurrency | P1 | `Core/`, `Vad/`, `Audio.Windows/` | COM RCW lifetime, wyciek `_dataReady`, blokady pod `_gate`, `PropVariant`, `NaN`/`Inf` VAD, ownership `DeviceId`/`PersistentId`, rollback dziennika, `MuteReason.Speech` w hold/release hold, media resume na shutdown, reset VAD po dropie | Wave 1 (`2be4963`) + Wave 4 (`9230c74`) | **VERIFIED FIXED** |
| ARCH-001..004 | Architektura/Reliability | P1 | `Settings.cs`, `ApplicationCoordinator.cs`, `AppHost.cs`, `HangRecovery.cs` | Atomowość plików, thread-safety `SettingsService`, `Dispose` idempotentność, PID watchdoga, backoff, uchwyty `SingleInstance`, ujemny krok zegara | Wave 1 (`2be4963`) + Wave 2 (`fc79718`) | **VERIFIED FIXED** |
| SEC-002..010 | Bezpieczeństwo/CI | P1 | `Updates/`, `SystemIntegration.cs`, `ApplicationRules.cs`, `WindowsServices.cs`, `ProgramIcons.cs`, `DiagnosticReport.cs`, `verify-release.ps1`, `.github/` | Krzywa P-256, TOCTOU po `PrepareAsync`, `InstallWhenIdle` gate, HTTPS & traversal, `rollback.sha256`, `System32` DLL search paths, bypass przecinkiem w hotkey, ReDoS timeout, `%WINDIR%\explorer.exe`, limit WIC 16 MP, redakcja `/`/domeny, CI `persist-credentials: false`, `dependabot.yml` | Wave 2 (`fc79718`) + Wave 4 (`9230c74`) + Wave 5 (`c88949c`, `4fba790`) | **VERIFIED FIXED** |
| SEC-011 | Release/Store | P1 | Binaria PE (`Setup.exe`, `Update.exe`, `EvoMute.Wpf.exe`, DLL) | Brak podpisu Authenticode / Azure Trusted Signing | Wymaga certyfikatu CA właściciela | **OPEN (External Blocker)** |
| STORE-001 | Store | P1 | Dystrybucja EXE / MSIX | Brak projektu MSIX / `StartupTask` oraz brak statycznego HTTPS URL bez przekierowań 302 dla Store EXE | Udokumentowano w [10-microsoft-store-readiness.md](10-microsoft-store-readiness.md) | **OPEN (External Blocker)** |
| UX-001..005, A11Y-001..002, L10N-001, DESK-001 | UI/UX/A11y/L10N | P1–P2 | `App.Wpf/` | Balon aktualizacji, tooltip, warstwowy `Escape`, `Alt+Left`, `TabIndex`, `LiveSetting`, kontrast ≥3:1, `Waveform` brushed cache + DPI snap, `ShortcutsPage` bez auto-record, polski przecinek `1,2 s`, zmiana języka w locie, `About.Licence` | Wave 3 (`e5afc12`) + Wave 4 (`9230c74`) | **VERIFIED FIXED** |
| PERF-001 | Wydajność | P1 | `MemoryTrim.cs`, `EvoMute.App.Wpf.csproj`, `Waveform.cs` | Podwójny blokujący Gen2+LOH GC + `EmptyWorkingSet`, wyłączony Concurrent GC i Tiered PGO, 51× `PushOpacity` | Wave 2 (`fc79718`) + Wave 3 (`e5afc12`) | **VERIFIED FIXED** |
| QA-001..009 | QA/Testy | P0–P1 | `tests/`, `scripts/` | Brak fuzzera SM/VC, testy timing-blind, tautologiczny test `ShouldNotify`, `AssertNonBlank` bez wariancji, brak testów mutacyjnych, `smoke-test.ps1` nie sprawdzał WPF+watchdog, `crash-test.ps1` bez `try/finally`/exit-code, `soak-test.ps1` bez budżetów | Wave 4 (`9230c74`) + Wave 5 (`c88949c`) + Wave 6 | **VERIFIED FIXED** |
| RELOPS-001..005 | Release/Compliance | P0–P1 | `scripts/*.ps1`, `.config/dotnet-tools.json`, `.github/workflows/*.yml` | Pin `cyclonedx`, `--locked-mode` (poprawiony `-r` w `4fba790`), UTF-8 no-BOM, ASCII regex w PS 7 (`4fba790`), pin SHA-256 Silero, SBOM `bom-ref`/`licenses`, wymagany `CHANGELOG.md`, `winget-manifest.ps1` | Wave 5 (`c88949c`) + Wave 6 (`4fba790`) | **VERIFIED FIXED** |
| DOC-001..005, PRIV-001 | Dokumentacja | P2 | `SECURITY.md`, `PRIVACY.md`, `THIRD_PARTY_NOTICES.md`, `README.md`, `README.pl.md`, `CHANGELOG.md` | Niespójny spis plików, błędne info o fontach, brak `System.Speech`/ONNX notes, uszkodzone linki `../../`, brak `overview.png` i linków w PL README | Wave 5 (`c88949c`) | **VERIFIED FIXED** |
| QA-HW-001 | QA/Sprzęt | P1 (release gate) | `MANUAL_TEST_PLAN.md` | Brak mikrofonu, słuchawek Bluetooth, realnych rozmów, sleep, Win10 i ARM64 runtime na hoście audytu | Zapisano jako `BLOCKED`/`NOT TESTED` | **OPEN (Hardware Gate)** |
| RELOPS-006 | Release | P2 | Git / GitHub | `origin/main` jest w tyle za `modernization/evomute-3`; `release.yml` nigdy nie uruchomiony na GitHub | Nie wykonywano `push` bez autoryzacji | **OPEN (Owner Action)** |
| LIC-001 | Licencje | P2 | `Velopack 1.2.161` | Osadzone zależności Rust w `Setup.exe`/`Update.exe` poza zakresem `compliance.ps1` | Jawnie ujawnione w `THIRD_PARTY_NOTICES.md` | **ACCEPTED RISK** |
| LIC-002 | Licencje | P3 | `tests/EvoMute.IntegrationTests/Data/silero-test.wav` | Brak jawnej noty pochodzenia/licencji próbki testowej | Do uzupełnienia (nie jest dystrybuowana) | **OPEN (P3)** |
| ARCH-009 | Architektura | P3 | `src/EvoMute.App.Wpf/Updating.cs` | Ostrzeżenie Velopack CLI o `VelopackApp.Run()` poza `Main()` | Bezpieczne do pozostawienia lub refaktoringu w v3.1 | **OPEN (P3)** |
| PRIV-002 | Dokumentacja | P3 | `UPDATE_SECURITY.md` | Stary wiersz w tabeli zagrożeń o niesprawdzaniu `rollback/` | `rollback.sha256` jest już zaimplementowany | **OPEN (P3)** |

## Bilans defektów

- **Otwarte defekty P0 w kodzie aplikacji:** **0** (jedyny P0 `SEC-001` to pusty klucz podpisu wymagający działania właściciela).
- **Otwarte defekty P1 w kodzie aplikacji:** **0** (pozostałe P1 to blokery certyfikacyjne/sprzętowe poza kodem: Authenticode, Store packaging/URL, fizyczna macierz testowa).
- **Wszystkie wykryte usterki kodu P1/P2/QA/UI/CI/Docs:** naprawione, przetestowane i zweryfikowane.
