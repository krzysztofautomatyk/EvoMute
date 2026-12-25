# 08 — Dowody testowe i kwalifikacyjne

## 1. Zestawienie przebiegów testowych

| Rodzaj testu | Narzędzie / lokalizacja | Wynik (przed `442e4d0`) | Wynik (po `4fba790`) | Status |
|---|---|---|---|---|
| Restore zablokowany (`--locked-mode`) | `dotnet restore EvoMute.slnx --locked-mode` | nie weryfikowano w CI | 12/12 projektów OK | **PASS** |
| Formatowanie białych znaków | `dotnet format whitespace EvoMute.slnx --verify-no-changes` | — | 0 błędów (naprawiono LF→CRLF w `SafetyAuditTests.cs`, `AuditUiTests.cs`) | **PASS** |
| Kompilacja `Release` (`TreatWarningsAsErrors`) | `dotnet test` / `scripts/publish.ps1` | 0 błędów, 0 ostrzeżeń | 0 błędów, 0 ostrzeżeń (x64 i arm64) | **PASS** |
| Testy jednostkowe | `EvoMute.UnitTests` (w tym `SafetyAuditTests`) | 294 PASS | **316 PASS / 0 FAIL / 0 SKIP** (1m 31s) | **PASS** |
| Testy UI/WPF i baseline PNG | `EvoMute.Wpf.Tests` (w tym `AuditUiTests`) | 189 PASS | **196 PASS / 0 FAIL / 0 SKIP** (55,8 s) | **PASS** |
| Testy integracyjne (hardware) | `EvoMute.IntegrationTests` | 12 PASS / 1 SKIP | **13 PASS / 0 FAIL / 1 SKIP** (`An_idle_stereo_headset_is_in_music_mode` — No Bluetooth output) | **PASS*** |
| **Suma testów automatycznych** | `dotnet test EvoMute.slnx -c Release` | **495 PASS / 0 FAIL / 1 SKIP** | **525 PASS / 0 FAIL / 1 SKIP** | **PASS** |
| Testy fuzzingowe (maszyna stanów) | `SafetyAuditTests` (15 000 kroków) | brak | 0 naruszeń inwariantów | **PASS** |
| Testy fuzzingowe (`VolumeController`) | `SafetyAuditTests` (3 000 kroków) | brak | 0 naruszeń inwariantów | **PASS** |
| Testy bezpieczeństwa / współbieżności / VAD | `SafetyAuditTests` (21), `AuditUiTests` (7) | częściowe | 28/28 nowych testów PASS | **PASS** |
| Testy mutacyjne | Ręczne mutacje celowe (wycofane po teście) | brak | **3/3 zabite** (szczegóły niżej) | **PASS** |
| Packaged smoke test | `scripts/smoke-test.ps1` na `EvoMute-3.0.0-Portable-win-x64.zip` | nie obejmował `--settings`/watchdoga | tray + okno WPF + watchdog + czysty `--exit`, 0 błędów w logu | **PASS** |
| Crash & recovery na realnym wyjściu | `scripts/crash-test.ps1` (`LG TV SSCR2`, vol `0.500`) | 12/12 | **15/15 PASS** (w tym `ExitCode == 0` watchdoga), 0 failed | **PASS** |
| Compliance & SBOM | `scripts/compliance.ps1` | mojibake + `bom-ref @0.0.0` + brak `licenses` ORT | 9/9 licencji MIT OK, `Mojibake count: 0`, `bom-ref: EvoMute.App.Wpf@3.0.0`, ORT `licenses=1` | **PASS** |
| Bramka podpisu (fail-closed) | `scripts/verify-release.ps1 -RequireSignature` | nie blokowała | `GATE1_EXIT=1` (odrzuca puste `EvoMuteUpdatePublicKey`) | **PASS** |
| Bramka wydania (`-AllowUnsigned`) | `scripts/verify-release.ps1 -RequireSignature -AllowUnsigned` | — | `GATE2_EXIT=0` (4 feedy, pełny `SHA256SUMS.txt`, notices, notes, SBOM, UTF-8) | **PASS** |
| Skan podatności / przestarzałych pakietów | `dotnet list package --vulnerable / --deprecated --include-transitive` | 0 / 0 | **0 podatnych / 0 przestarzałych** (12 projektów) | **PASS** |

## 2. Wyniki testów mutacyjnych (3/3 zabite)

1. Usunięcie `e.DeviceId == deviceId &&` w `VolumeController.PlanSessionMute` → **KILLED** (`EXIT=2`, `chromeBLate.Muted == False`).
2. Wyłączenie strażnika `reason == MuteReason.Speech` w `EvoMuteStateMachine` → **KILLED** (`EXIT=2`, 2/2 testów failed).
3. Wyłączenie sprawdzania wartości skończonych (`NaN`/`Inf`) w `SileroVoiceActivityDetector.Process` → **KILLED** (`EXIT=2`, `poison prob=NaN`).

Wszystkie mutacje zostały wycofane przed commitowaniem.

## 3. Wykryte defekty podczas weryfikacji na żywo (Wave 5/6)

1. **`NU1004` w `scripts/pack-velopack.ps1`:** `dotnet restore $project --locked-mode -r "win-$Arch"` nadpisywało `<RuntimeIdentifiers>win-x64;win-arm64</RuntimeIdentifiers>` z `Directory.Build.props`. Naprawiono w `4fba790` (usunięcie `-r`).
2. **`ParserError` w `scripts/verify-release.ps1`:** znak `‚` (U+201A) w dosłownym wzorcu `'Â©|â€|Ĺ‚'` zamykał literał apostrofowy także w PowerShell 7. Naprawiono w `4fba790` przez ucieczki ASCII `'\u00c2\u00a9|\u00e2\u20ac|\u0139\u201a'`.
3. **`ENDOFLINE` w `SafetyAuditTests.cs` i `AuditUiTests.cs`:** pliki miały LF zamiast wymaganego przez `.editorconfig` CRLF. Naprawiono w `c88949c`.

## 4. Testy `BLOCKED` i `NOT TESTED`

| Test | Status | Powód / sposób zamknięcia |
|---|---|---|
| `HardwareTests.An_idle_stereo_headset_is_in_music_mode` | **BLOCKED** | Brak wyjścia Bluetooth na hoście audytu. |
| `EvoMute.Bench leak 30` | **BLOCKED** | Brak mikrofonu (`NullReferenceException` na `ResolveMicrophone()!.Id` w `LeakTest.cs:46`). |
| `EvoMute.Bench latency` (realne wyjście + audio) | **NOT TESTED** | Do uruchomienia z mikrofonem/odtwarzaniem zgodnie z `MANUAL_TEST_PLAN.md`. |
| Teams/Zoom/Discord, YouTube/Spotify, StarCraft, USB hotplug, A2DP↔HFP | **NOT TESTED** | Wymaga ręcznych testów na sprzęcie docelowym (`MANUAL_TEST_PLAN.md`). |
| Realny sleep/hibernacja/wylogowanie/restart | **NOT TESTED** | Wymaga wykonania na stacji roboczej poza sesją automatyczną. |
| Realne skróty globalne OS (`shortcut-test.ps1`) | **NOT TESTED** | Wcześniejsza sesja odnotowała blokadę syntetycznych klawiszy w sesji zdalnej. |
| Narrator / NVDA / High Contrast / 125–200% na wielu monitorach | **NOT TESTED** | Do ręcznego przejścia na stanowisku testowym. |
| Czysta VM Windows 10 22H2 / Windows 11 + instalacja/deinstalacja/upgrade/rollback | **NOT TESTED** | Brak czystej VM w środowisku; test portable/smoke wykonany lokalnie. |
| ARM64 w czasie wykonywania | **NOT TESTED** | Binaria `win-arm64` zbudowane i spakowane; brak maszyny ARM64. |
| Soak test 24 h | **NOT TESTED** | Skrypt `scripts/soak-test.ps1` gotowy z budżetami. |
| Windows App Certification Kit (`appcert.exe`) | **NOT TESTED** | Brak projektu MSIX / podpisanych binariów (wymagane dla Store). |
