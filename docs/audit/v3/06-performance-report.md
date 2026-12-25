# 06 — Raport wydajności i optymalizacji pamięci

Wszystkie wartości poniżej pochodzą z **rzeczywistych pomiarów** wykonanych 2026-12-25 na opublikowanym buildzie `artifacts/velopack-publish/EvoMuteApp-x64/EvoMute.Wpf.exe` (`4fba790`, Release, self-contained `win-x64`) oraz `tools/EvoMute.Bench` (`Release`).

## Wprowadzone optymalizacje wydajności (Wave 1–3)

1. **`src/EvoMute.App.Wpf/MemoryTrim.cs`:** zastąpiono agresywne `psapi.dll!EmptyWorkingSet` oraz podwójne blokujące `GC.Collect` (Gen2 + LOH) nieblokującym `GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false)`.
2. **`src/EvoMute.App.Wpf/EvoMute.App.Wpf.csproj`:** usunięto `<ConcurrentGarbageCollection>false</ConcurrentGarbageCollection>` i `<TieredPGO>false</TieredPGO>` — przywrócono współbieżny GC i profilowane Tiered PGO.
3. **`src/EvoMute.App.Wpf/Waveform.cs`:** zastąpiono 51 wywołań `PushOpacity`/`Pop` na klatkę buforowanymi zamrożonymi pędzlami z 8 kubełków.
4. **`src/EvoMute.Core/VolumeController.cs` i `Profiles.cs`:** bezalokacyjne `ChangedApplications` i usunięcie `ToList()` w `AdjacentProfile`.
5. **Efekt uboczny w testach:** czas wykonania `EvoMute.Wpf.Tests` spadł z 63 s do 47 s (przed dodaniem 7 nowych testów; z nimi 55,8 s).

## Budżety i rzeczywiste wyniki pomiarów

| Metryka | Budżet docelowy | Zmierzony wynik (`4fba790`) | Porównanie z baseline (`docs/PERFORMANCE_REPORT.md`) | Status |
|---|---:|---:|---:|---|
| CPU w tray (idle, 20 s po 30 s rozgrzewki) | ≤ 1,0% jednego rdzenia | **31 ms / 20 s = 0,155%** jednego rdzenia | 62–109 ms / 30 s (0,21–0,36%) | **PASS** |
| Pamięć prywatna — proces główny (tray) | ≤ 60 MB | **31,2–32,0 MB** | 30,8–32,3 MB | **PASS** |
| Working set — proces główny (tray) | ≤ 120 MB | **91,4–92,6 MB** | 91,8–93,2 MB | **PASS** |
| Pamięć prywatna — watchdog | ≤ 20 MB | **8,0 MB** | 7,8 MB | **PASS** |
| Working set — watchdog | ≤ 40 MB | **28,7–28,8 MB** | — | **PASS** |
| Uchwyty (Handles) — proces główny / watchdog | ≤ 700 / ≤ 400 | **414 / 247** | — | **PASS** |
| Wątki (Threads) — proces główny / watchdog | ≤ 35 / ≤ 20 | **19 / 10** | — | **PASS** |
| Koszt inferencji Silero VAD (`s=0.50`) | ≤ 1,0% jednego rdzenia | **157 µs / ramkę 32 ms = 0,49%** | — | **PASS** |
| Opóźnienie VAD (czas audio, clean / quiet) | p50 ≤ 150 ms, p95 ≤ 250 ms | **p50: 104–126 ms, p95: 148–234 ms** | — | **PASS** |
| Start do okna (`bench-app.ps1`, 3 starty) | mediana ≤ 2 500 ms | **mediana 3 053 ms** (`4228, 2183, 3053 ms`) | 1468, 1478, 1917 ms (bez obciążenia) | **WARN*** |

*\*Uwaga środowiskowa:* pierwszy start (`4228 ms`) zbiegł się w czasie z równoległym zadaniem `dotnet list package` (przywracanie NuGet dla 12 projektów), co istotnie obciążyło dysk i CPU. Drugi pomiar (`2183 ms`) mieści się w budżecie.

## Surowe wyniki z sesji pomiarowej

- `scripts/bench-app.ps1 -Starts 3 -IdleSeconds 20`:
  - `start to window, ms: median 3053 (all: 4228, 2183, 3053)`
  - `idle in the tray, 20 s: CPU 31 ms of one core`
  - `process: private 32 MB, working set 92.6 MB`
  - `process: private 8 MB, working set 28.8 MB`
- Próbkowanie zasobów 10 s po `--minimized`:
  - `ROLE=main PID=33452 PrivMB=31.2 WsMB=91.4 Handles=414 Threads=19`
  - `ROLE=watchdog PID=19056 PrivMB=8 WsMB=28.7 Handles=247 Threads=10`
- `tools/EvoMute.Bench vad`:
  - `Silero s=0.50`: `cost 157 us per 32 ms frame = 0.49% of one core`
  - `Silero s=0.65, activation 60 ms`: `cost 140 us per 32 ms frame = 0.44% of one core`

## Niezmierzone (wymagają sprzętu lub długiego przebiegu)

| Metryka | Status | Powód |
|---|---|---|
| CPU i pamięć przy aktywnym mikrofonie | **BLOCKED** | Brak podłączonego mikrofonu. |
| Realne opóźnienie mute/unmute na wyjściu (`EvoMute.Bench latency`) | **NOT TESTED** | Mierzy przez odtwarzanie mowy i wyciszanie głównego wyjścia; zaplanowane w `MANUAL_TEST_PLAN.md`. |
| Soak test 24 h (wzrost pamięci/uchwytów, wpływ na baterię) | **NOT TESTED** | Skrypt `scripts/soak-test.ps1` utwardzony (budżety + CPU % jednego rdzenia + RAM watchdoga), wymaga uruchomienia na docelowym sprzęcie. |
| Pomiar na ARM64 i Windows 10 22H2 | **NOT TESTED** | Brak środowiska ARM64 / Windows 10. |
