# 03 — Audyt silnika audio, WASAPI, DSP/VAD i współbieżności

## Najważniejszy invariant bezpieczeństwa

> **EvoMute nie może pozostawić użytkownika z permanentnie wyciszonym dźwiękiem ani nadpisywać jego świadomych zmian głośności czy wznawiać muzyki zatrzymanej ręcznie.**

Mechanizmy obrony zweryfikowane w kodzie i testach:
1. **Dziennik odzyskiwania (`recovery.json`):** zapisywany przed wyciszeniem/ściszeniem; porażka zapisu wycofuje wpis i **nie wycisza** wyjścia.
2. **Ownership tracking:** filtracja po `DeviceId` i niepustym `PersistentId`, zwalnianie własności po ręcznej zmianie głośności użytkownika.
3. **Proces nadzorczy (`--watchdog`):** monitoruje PID procesu głównego i odzyskuje audio po `SIGKILL`/crashu (`crash-test.ps1`: **15/15 PASS**).
4. **Odzyskiwanie przy starcie (`--restore` / startup):** czyści również osierocone wpisy po crashu (`UndoInherited`) oraz uszkodzone dzienniki (kopia `.bad`) i przeterminowane (>30 dni).
5. **Kolejność zamykania / usypiania:** `_volume.RestoreNow()` → `StopCapture()` → `restored?.Invoke()` → `TryResumeMedia()`.

## Ustalenia i poprawki (Wave 1 i Wave 2)

| ID | Severity | Lokalizacja | Problem | Rozwiązanie | Status |
|---|---|---|---|---|---|
| AUD-001 | P1 | `src/EvoMute.Audio.Windows/CoreAudioInterop.cs` | Brak `[DefaultDllImportSearchPaths(System32)]` na `PropVariantClear`, brak `[PreserveSig]` na `IAudioCaptureClient.GetBuffer`, nieprecyzyjne `ClsCtxLocal`. | `ClsCtxLocal = 5`, `System32` search path, `[PreserveSig]`. | FIXED (`2be4963`) |
| AUD-002 | P1 | `src/EvoMute.Audio.Windows/AudioCaptureService.cs` | Wyciek uchwytu `_dataReady` przy błędzie `Open()`; późne callbacki z zawieszonego sterownika po `Dispose()`. | Alokacja `_dataReady` po `Open()`, flaga `_disposed`, `ReadPacket()` zwraca `bool`, obsługa `AUDCLNT_S_BUFFER_EMPTY`, `frames == 0`, `data != 0`, `try/finally ReleaseBuffer`. | FIXED (`2be4963`) |
| AUD-003 | P1 | `src/EvoMute.Audio.Windows/AudioSessionManager.cs` | Niekompletne zwalnianie RCW COM; wywołania COM pod `_gate` grożące zakleszczeniem przy zawieszeniu sterownika/audiodg. | Pełne `ReleaseManager`/`Dispose`, cache `ISimpleAudioVolume`, obsługa `Win32Exception`, wywołania COM oraz `UnregisterAndRelease(created)` poza `lock (_gate)`. | FIXED (`2be4963`, `fc79718`) |
| AUD-004 | P1 | `src/EvoMute.Audio.Windows/AudioDeviceManager.cs` | Wyścig na `headsets.txt`, brak `try/catch` per urządzenie/sesja, ryzyko wycieku `PropVariant`. | Lock `_stereoGate` + atomowy zapis `headsets.txt`, izolacja błędów per urządzenie/sesja, sprawdzenie `VT_UI4`, `PropVariantClear` w `finally`, `Dispose()` zwalnia `_enumerator`. | FIXED (`2be4963`) |
| AUD-005 | P1 | `src/EvoMute.Audio.Windows/RunningApplications.cs` | Wyciek uchwytów `Process` i nieobsłużone `Win32Exception`. | Pełne `Dispose` obiektów `Process`, obsługa `Win32Exception`. | FIXED (`2be4963`) |
| AUD-006 | P1 | `src/EvoMute.Audio.Windows/MediaPlayback.cs` | Wywołania WinRT GSMTC z STA mogą zawiesić wątek; brak ścisłego śledzenia sesji wstrzymanych przez EvoMute. | Offload STA→MTA w `Run<T>`, anulowanie + obserwator błędów przy timeoucie, czyszczenie `_manager` przy `COMException`, śledzenie `_pausedSessions` w pamięci, `SettleTime = 500 ms`. | FIXED (`2be4963`) |
| AUD-007 | P1 | `src/EvoMute.Vad/SileroVoiceActivityDetector.cs` | Częściowa inicjalizacja nie sprzątała zasobów; `NaN`/`Infinity` w ramkach mogło trwale zatruć ukryty stan LSTM ONNX. | Czyszczenie w `Dispose()` przy częściowej inicjalizacji; sanityzacja `NaN`/`Inf` na wejściu i wyjściu z `Reset()`. | FIXED (`2be4963`) |
| AUD-008 | P1 | `src/EvoMute.Core/VolumeController.cs` | Brak persystencji `Confirmed`, brak rollbacku przy błędzie zapisu dziennika, brak filtrowania `DeviceId`/`PersistentId` dla sesji o tej samej aplikacji na wielu urządzeniach. | Usunięto `[JsonIgnore]` z `Confirmed`; rollback nowo dodanych wpisów i snapshotu przy błędzie `_journal.Write`; filtracja po `DeviceId` i niepustym `PersistentId`; obsługa `CoarseTolerance` dla nie-BT wyjść; `UndoInherited` sprząta siostrzane sesje po crashu; `Recover` filtruje nulle i usuwa przeterminowane dzienniki. | FIXED (`2be4963`) |
| AUD-009 | P1 | `src/EvoMute.Core/EvoMuteStateMachine.cs` | `SetHold`/`ReleaseHold` przyjmowały `MuteReason.Speech`; `_waitForSilence` mogło przetrwać `Hold()`/`Abort()`. | Odrzucenie `MuteReason.Speech` w `SetHold` i `ReleaseHold` (także gdy `!IsHeld`, naprawione w `9230c74`); czyszczenie `_waitForSilence`. | FIXED (`2be4963`, `9230c74`) |
| AUD-010 | P1 | `src/EvoMute.Core/ApplicationCoordinator.cs` | Brak wznowienia mediów przy zamknięciu; `ApplySettings` z `Enabled=false` mogło wywołać glitch fade; nieciągłości bufora `_samplesDropped` nie resetowały VAD; zegar ścienny zamiast monotonicznego dla `LongMuteTime`. | `TryResumeMedia()` na shutdown i w `SettlePending`; wczesny zwrot w `ApplySettings` gdy `!Enabled` oraz w `Suspend`/`PrepareForUpdateAsync` gdy `!Post`; poprawna kolejność `SuspendNow`; reset VAD przy `_samplesDropped` i `StopCapture`; monotoniczny `_currentMuteTimestamp`; backoff 1→15 s w `SettlePending`; blokada `ProfileRequested` w trakcie suspend. | FIXED (`2be4963`) |
| AUD-011 | P2 | `src/EvoMute.Core/Abstractions.cs` | Firefox zwraca nieczytelny hash AUMID w GSMTC — brak detekcji w kontrakcie. | Dodano `MediaApplications.IsOpaqueHash(string)` i pokryto testem w `SafetyAuditTests`. | FIXED (`2be4963`) |

## Rzeczywiste wyniki detektora VAD (`EvoMute.Bench vad`)

Wygenerowany korpus: 40 wypowiedzi, opóźnienie liczone w czasie audio od początku mowy do decyzji wyciszenia:

| Detektor | Clean p50/p95 | Quiet -26 dB | White noise 10 dB | Low noise 5 dB | Music 10 dB | Fałszywe/min (biał./nisk./klaw./kaszel/muz.) | Koszt / 32 ms |
|---|---|---|---|---|---|---|---|
| RMS adaptive | 84 / 96 ms (0 miss) | 200 / 692 ms | 40 before speech | 40 before speech | 40 before speech | 1,0 / 1,0 / 0,0 / 30,0 / 9,6 | 1 µs (0,00%) |
| WebRTC mode 3 | 94 / 116 ms (0 miss) | 158 / 872 ms | 148 / 276 ms (1 early) | 340 / 894 ms (25/40 miss) | 40 before speech | 0,0 / 0,0 / 1,0 / 30,0 / 13,2 | 8 µs (0,02%) |
| **Silero s=0.50 (domyślny)** | **104 / 148 ms (0 miss)** | **126 / 224 ms (0 miss)** | **104 / 224 ms (0 miss)** | **116 / 170 ms (0 miss)** | **116 / 234 ms (0 miss)** | **0,0 / 0,0 / 0,0 / 0,0 / 0,0** | **157 µs (0,49%)** |
| Silero s=0.65 | 94 / 138 ms (0 miss) | 116 / 224 ms (0 miss) | 104 / 224 ms (0 miss) | 116 / 170 ms (0 miss) | 106 / 234 ms (0 miss) | 0,0 / 0,0 / 0,0 / 0,0 / 0,5 | 238 µs (0,74%) |
| Silero s=0.80 | 94 / 116 ms (0 miss) | 116 / 148 ms (0 miss) | 96 / 224 ms (0 miss) | 116 / 170 ms (0 miss) | 96 / 170 ms (0 miss) | 0,0 / 0,0 / 0,0 / 0,0 / 1,8 | 164 µs (0,51%) |
| Silero s=0.65, act=60 ms | 62 / 106 ms (0 miss) | 84 / 192 ms (0 miss) | 72 / 192 ms (0 miss) | 84 / 138 ms (0 miss) | 74 / 202 ms (0 miss) | 0,0 / 0,0 / 0,0 / 0,0 / 0,5 | 140 µs (0,44%) |

## Scenariusze wymagające sprzętu fizycznego (status uczciwy)

| Scenariusz | Status | Powód |
|---|---|---|
| Odzyskiwanie po `Stop-Process -Force` w 3 trybach (`watchdog` + `next start`) | **PASS** | Zweryfikowano na realnym wyjściu `LG TV SSCR2` (`crash-test.ps1`: 15/15 PASS). |
| Słuchawki Bluetooth A2DP ↔ HFP i test `An_idle_stereo_headset_is_in_music_mode` | **BLOCKED** | Brak podłączonych słuchawek Bluetooth. |
| Dyktowanie z fizycznym mikrofonem i `EvoMute.Bench leak` | **BLOCKED** | Brak mikrofonu (`leak 30` rzucił oczekiwany NRE na `ResolveMicrophone()!.Id`). |
| YouTube, Spotify, przeglądarki, Teams, Zoom, Discord, StarCraft (voice chat) | **NOT TESTED** | Wymaga ręcznej weryfikacji z kontami/aplikacjami wg `MANUAL_TEST_PLAN.md`. |
| Odłączanie mikrofonu/słuchawek USB, zmiana domyślnego urządzenia na żywo | **NOT TESTED** | Symulowane w testach jednostkowych; brak fizycznego sprzętu na hoście. |
| Fizyczne uśpienie, hibernacja, wylogowanie i restart | **NOT TESTED** | Ścieżki zdarzeń `SystemEventsBridge` zweryfikowane w kodzie i testach symulowanych. |
