# 05 — Audyt UI/UX, dostępności (A11y) i ergonomii desktopowej

## Metodologia

Przeprowadzono audyt kodu XAML/ViewModel, kontrastów WCAG, nawigacji klawiaturą, zachowania tray i multi-DPI oraz przegląd wyrenderowanych zrzutów bazowych w `tests/EvoMute.Wpf.Tests/Baselines/` (jasny i ciemny motyw). Inspekcja wizualna objęła `Dark-state-master.png`, `Light-state-master.png`, `Dark-Updates.png`, `Dark-Automation.png` oraz `Dark-Devices.png` — układ, odstępy, kontrasty i typografia są spójne i czytelne.

## Kluczowe poprawki wprowadzone w Wave 3 (`e5afc12`)

| Obszar | ID | Zmiana | Weryfikacja |
|---|---|---|---|
| System tray | UX-001 | Powiadomienie o aktualizacji kieruje do `UpdatesRequested`; bezpośrednie `RequestExit()`; skracanie tooltipu wielokropkiem `"…"`; regeneracja ikon na `DisplaySettingsChanged`. | `AuditUiTests` + `Wpf.Tests` (196/196 PASS) |
| Chrome i nawigacja okna | UX-002 | Warstwowa obsługa `Escape` (nie zamyka onboardingu, cofa podstrony, czyści `IsAdding`/`IsSelecting`/`Search`, zachowuje anulowanie nagrywania w `ShortcutsPage`); `Alt+Left`/`BrowserBack` w onboardingu; tooltip `Maximize` + śledzenie `_maximizePressed`; szerszy `Caption` (38 px) i czerwony hover `CaptionClose` (`#C42B1C`); `Root.Margin` dzielony przez skalę DPI; `DialogWindow` ograniczany do obszaru roboczego. | `AuditUiTests` + `ContractTests` (PASS) |
| Kolejność Tab i czytniki ekranu | A11Y-001 | Poprawiona kolejność `TabIndex` w `Sidebar`; `LiveSetting` na `SaveFailed`, `Updates.Banner` i `OnboardingProgress`; `HelpText` dla `SwitchRow`/`OptionCard`; wyłączony trigger na `Box`; `Meter` z ramką 1 px `Evo.Stroke`. | `Wpf.Tests` (PASS) |
| Kontrast WCAG i rysowanie | A11Y-002 | `ReadableNonText` (≥3:1) dla przełącznika `Switch` na `Surface`; w `Waveform.cs` zastąpienie 51× `PushOpacity`/`Pop` buforowanymi pędzlami z 8 kubełków, min. opacity `0.72` i DPI pixel snapping. | `AuditUiTests` (ekstremalny akcent ≥3:1 PASS) + wizualna inspekcja PNG |
| Onboarding | UX-003 | Ostrzeżenie BT przeniesione pod mikrofon; dodany `HasOutputProblem`; ukrycie testu mikrofonu przy `MicrophoneBlocked`; link `"Restore audio"` w kroku 3. | `Wpf.Tests` (PASS) |
| Skróty klawiszowe | UX-004 | `ShortcutsPage` nie uruchamia automatycznie nagrywania po Fokusie Tab; natychmiastowa synchronizacja `CaptureShortcuts`; obsługa `Win` i czyszczenia niezmodyfikowanym `Back`/`Delete`; komunikat live-region. | `AuditUiTests` + `ContractTests` (PASS) |
| Strona Aktualizacji i O programie | UX-005 | Ikona tarczy/ostrzeżenia na `UpdatesPage`, ograniczona wysokość opisu zmian (`ScrollViewer MaxHeight="220"`); podpięty link `ProjectPage.Licence` (`About.Licence`); poprawione `Updates.Unknown` (`"Not checked yet"` / `"Jeszcze nie sprawdzono"`), `ReleaseHeadset`, `About.Home` (`"Projekt na GitHubie"`). | `Dark-Updates.png` + `Wpf.Tests` (PASS) |
| Lokalizacja (EN/PL) | L10N-001 | Formatowanie `Strings.CurrentCulture` (polski przecinek `1,2 s` i daty); odbudowa `Modes`/`Channels`/`SpeechText` przy zmianie języka w locie; parytet kluczy `en.json` ↔ `pl.json` (**429/429**). | `AuditUiTests` (PASS) |
| Zarządzanie zasobami UI | DESK-001 | `try/finally` zwalnianie w `ApplicationsViewModel.Rescan()`; limit rozmiaru WIC w `ProgramIcons.ToPng`. | `AuditUiTests` (uszkodzony payload PNG PASS) |

## Ograniczenia weryfikacji UI/UX i dostępności

| Test | Status | Uwagi |
|---|---|---|
| Automatyczne testy WPF + rendering PNG (Dark/Light, 2 języki, layout 640×420) | **PASS** | 196/196 `Wpf.Tests`, zaktualizowane i sprawdzone wzorce bazowe. |
| Prawdziwy Narrator / NVDA | **NOT TESTED** | Wymaga ręcznego przejścia klawiaturą z włączonym czytnikiem ekranu. |
| Systemowy motyw High Contrast Windows | **NOT TESTED** | Styl kontrastowy istnieje i jest testowany w WPF; nie przełączano motywu OS. |
| Fizyczna zmiana skalowania 100–200% i konfiguracja wielomonitorowa | **NOT TESTED** | Testowane logicznie/renderowo, nie na przełączanych fizycznych monitorach. |
| Badanie użyteczności pierwszego uruchomienia (first-run study) | **BLOCKED** | Wymaga udziału użytkowników końcowych. |
