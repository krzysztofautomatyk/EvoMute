# 02 — Audyt architektury i jakości kodu

## Struktura rozwiązania

Rozwiązanie `EvoMute.slnx` składa się z 12 projektów z czytelną separacją odpowiedzialności:

- `src/EvoMute.Core` — domena, maszyna stanów (`EvoMuteStateMachine`), `ApplicationCoordinator`, `VolumeController`, `SettingsService`, `ApplicationRules`, `Profiles`, `Shortcuts` (czysty .NET 11, bez zależności Windows/WPF/sieci).
- `src/EvoMute.Vad` — detektor `SileroVoiceActivityDetector` (ONNX Runtime + `silero_vad_16k_op15.onnx`).
- `src/EvoMute.Audio.Windows` — integracja WASAPI/Core Audio, `AudioCaptureService`, `AudioSessionManager`, `AudioDeviceManager`, `MediaPlayback`, `RunningApplications`.
- `src/EvoMute.Updates` i `src/EvoMute.Updates.Velopack` — kontrakt aktualizacji, weryfikacja podpisów ECDSA P-256 i jedyny adapter sieciowy w `src/`.
- `src/EvoMute.Infrastructure` — `AppHost`, `Watchdog`, `HangRecovery`, `SingleInstance`, `SystemEventsBridge`, `SystemIntegration`, `DiagnosticReport`, `Strings`, `Installation`, `LegacyMigration`.
- `src/EvoMute.App.Wpf` — interfejs WPF, zasobnik systemowy (`TrayView`/`TrayViewModel`), strony ustawień i onboardingu.
- `tools/EvoMute.Sign`, `tools/EvoMute.Bench` oraz testy `EvoMute.UnitTests`, `EvoMute.IntegrationTests`, `EvoMute.Wpf.Tests`.

**Weryfikacja izolacji sieciowej:** `CoordinatorTests.Only_the_update_adapter_contains_network_code` (rozszerzony w Wave 4 o szerszy regex API sieciowych) przechodzi — żaden projekt w `src/` poza `src/EvoMute.Updates.Velopack` nie zawiera kodu sieciowego.

## Ustalenia i wprowadzone poprawki

| ID | Severity | Lokalizacja | Problem (dowód) | Rozwiązanie | Status |
|---|---|---|---|---|---|
| ARCH-001 | P1 | `src/EvoMute.Core/Settings.cs` | `SettingsService` i `AtomicFile.Write` nie gwarantowały atomowej izolacji zapisu (stała nazwa `.tmp`) ani bezpiecznego odczytu/zapisu z wielu wątków. | Unikalna nazwa pliku tymczasowego, czyszczenie w `catch`, `AtomicFile.Delete` z retry, synchronizacja `Lock` + `volatile _current`, wywołanie zdarzenia poza lockiem, `Parse` woła `KeepCopy()` maks. raz. | FIXED (`2be4963`) |
| ARCH-002 | P1 | `src/EvoMute.Core/ApplicationCoordinator.cs` | Błędy w `Publish()` lub subskrybentach mogły przerwać pętlę roboczą; `Dispose()` nie był w pełni idempotentny wobec równoległego wywołania i zamykania kolejki. | Ochrona `try/catch` w `Publish()` i subskrybentach; `Interlocked` `_disposed`, `volatile _stopping`, budzący no-op przed `CompleteAdding()`, `_queue.Dispose()`. | FIXED (`2be4963`) |
| ARCH-003 | P1 | `src/EvoMute.Infrastructure/AppHost.cs` | `AppDomain.UnhandledException` mógł konkurować z watchdogiem; `SingleInstance` nie zwalniał `RegisteredWaitHandle` i `_mutex`; brak walidacji PID dla `--watchdog`. | Walidacja PID (exit 2), delegacja do watchdoga albo ograniczony do 5 s restore w wątku tła, backoff restartów i bezpieczne `Dispose()` watchdoga, pełne zwalnianie uchwytów `SingleInstance`. | FIXED (`fc79718`) |
| ARCH-004 | P1 | `src/EvoMute.Infrastructure/HangRecovery.cs` | Zapis nieatomowy oraz podatność na cofnięcie zegara systemowego. | `AtomicFile.Write`, obsługa ujemnego kroku zegara, `StoppableTimer`, guard na `ProcessPath`. | FIXED (`fc79718`) |
| ARCH-005 | P2 | `src/EvoMute.Core/Settings.cs`, `Profiles.cs`, `Shortcuts.cs` | Duplikacja `CleanNames` względem `ApplicationRules.CleanName`, zbędna alokacja `ToList()` w `AdjacentProfile`, niespójne porównywanie wielkości liter. | Reużycie `ApplicationRules.CleanName`, usunięcie alokacji, porównania case-insensitive. | FIXED (`2be4963`) |
| ARCH-006 | P2 | `src/EvoMute.Infrastructure/Strings.cs` | Wyścigi przy przełączaniu języka, brak limitu rozmiaru zewnętrznego pliku JSON, nieatomowy zapis szablonu. | `volatile _current`/`_available`, limit 2 MB, case-insensitive `"auto"`, ignorowanie plików `_`, atomowy zapis szablonu, `CurrentCulture` w `Format()`. | FIXED (`fc79718`) |
| ARCH-007 | P2 | `src/EvoMute.Infrastructure/SystemEventsBridge.cs`, `Installation.cs`, `LegacyMigration.cs` | Brak anulowalnego CTS przy `SessionEnding` (60 s), brak `SessionLock`/`SessionUnlock`, podwójny restore w `Installation.Remove()`, nieatomowe kopie migracji. | Cancellable CTS + obsługa lock/unlock; `StopRunningCopy()` zwraca `bool`; atomowe kopie migracji i zachowanie `recovery.legacy.json`. | FIXED (`fc79718`) |
| ARCH-008 | P2 | `src/EvoMute.App.Wpf/Program.cs` | Brak `TaskScheduler.UnobservedTaskException`, ryzyko połknięcia wyjątków krytycznych (`OOM`, `AV`) w `Dispatcher`, brak `try/catch` i `Stop()` na timerze aktualizacji. | Dodano obsługę `UnobservedTaskException`, przepuszczanie wyjątków fatalnych i podczas `Verifying`, bezpieczny `timer.Tick`/`Stop()`. | FIXED (`fc79718`) |
| ARCH-009 | P3 | `src/EvoMute.App.Wpf/Updating.cs` | Ostrzeżenie Velopack CLI podczas pakowania: `VelopackApp.Run()` jest w `Updating.RunInstallerHooks()` zamiast bezpośrednio na początku `Main()`. | Pozostawiono bez nieuzasadnionej zmiany (hook działa w praktyce; wymagałby refaktoringu punktu wejścia w `Program.cs`). | OPEN (P3, zaakceptowane) |

## Gotowość do przyszłego portu na macOS

- Warstwa domeny (`EvoMute.Core`), detektor ONNX (`EvoMute.Vad`) oraz kontrakty (`EvoMute.Updates`) nie mają zależności Windows i kompilują się na `net11.0`.
- Warstwy platformowe (`EvoMute.Audio.Windows`, `EvoMute.Infrastructure`, `EvoMute.App.Wpf`) są odizolowane za interfejsami (`IAudioDeviceManager`, `IAudioCaptureService`, `IMediaPlayback`, `IRunningApplications`).
- Port na macOS wymagałby nowych adapterów opartych na CoreAudio / AudioUnit, `MediaPlayer`/`MPNowPlayingInfoCenter` oraz UI (Avalonia/MAUI/SwiftUI) bez zmian w rdzeniu reguł i maszyny stanów.

## Stan jakości buildu

- `Directory.Build.props`: `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`, `<EnableNETAnalyzers>true</EnableNETAnalyzers>`, `<AnalysisLevel>latest</AnalysisLevel>`, `<Deterministic>true</Deterministic>`, `<PathMap>` (brak wycieku lokalnych ścieżek `C:\Users\Krzysztof` do artefaktów), `<RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>`, `<RuntimeIdentifiers>win-x64;win-arm64</RuntimeIdentifiers>`.
- `Directory.Packages.props`: centralne zarządzanie wersjami (CPM), brak duplikatów i podatności.
- `dotnet restore EvoMute.slnx --locked-mode`: **PASS**.
- `dotnet format whitespace EvoMute.slnx --verify-no-changes --no-restore`: **PASS**.
- Kompilacja `Release` (x64 i arm64): **0 błędów, 0 ostrzeżeń**.
