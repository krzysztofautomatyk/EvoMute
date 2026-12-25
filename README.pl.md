<p align="center"><img src="assets/logo/evomute-256.png" width="128" alt="Logo EvoMute"></p>

# EvoMute

*[In English](README.md)* · [Przewodnik użytkownika](docs/USER_GUIDE.pl.md)

Inteligentne wyciszanie i ściszanie dźwięku w Windows z poszanowaniem prywatności: muzyka cichnie, gdy mówisz, i wraca, gdy
skończysz. Program siedzi przy zegarze i działa z programami korzystającymi z mikrofonu Windows. Mowa jest wykrywana w pamięci
komputera: bez nagrywania, konta i telemetrii. Sieć służy tylko do sprawdzania aktualizacji, które można wyłączyć.

<p align="center"><a href="assets/video/evomute-pl.mp4"><img src="assets/video/loop-pl.webp" width="800" alt="Animacja: muzyka milknie, gdy mówisz, i wraca, gdy skończysz"></a></p>

▶ **[Zobacz minutową animację](assets/video/evomute-pl.mp4)**: jaki problem rozwiązuje EvoMute (animacja poglądowa, wersja robocza).

> **Stan: 3.0.0, jeszcze niewydana.** Testy automatyczne przechodzą. Słuchawki, gry, rozmowy, uśpienie i długa praca **nie zostały sprawdzone na
> prawdziwym sprzęcie**. Zobacz [MANUAL_TEST_PLAN.md](MANUAL_TEST_PLAN.md). Zmiany: [CHANGELOG.md](CHANGELOG.md).

**[⬇ Pobierz dla Windows](https://github.com/krzysztofautomatyk/EvoMute/releases/latest)** (wybierz `EvoMute-<version>-Setup-win-x64.exe`)

**Z myślą o słuchawkach i dyktowaniu.** Przy głośnikach głosy w muzyce mogą uruchamiać wyciszanie.

| | |
|---|---|
| ![Przegląd](assets/screenshots/overview.png) | ![Automatyka](assets/screenshots/automation.png) |
| ![Profile](assets/screenshots/profiles.png) | ![Skróty klawiszowe](assets/screenshots/shortcuts.png) |

## Funkcje

* Wyciszanie wszystkiego, ściszanie albo działanie tylko na wybrane programy.
* Reguła dla każdej aplikacji: wycisz, ścisz, ścisz względem jej głośności, pomiń albo wstrzymaj EvoMute, dopóki działa.
* Profile (Domyślny, Gry, Praca, Spotkania, Transmisja i własne), przełączane ręcznie albo przez uruchomiony program.
* Skróty globalne, w tym natychmiastowe przywrócenie dźwięku.
* Twoje własne zmiany głośności zawsze wygrywają; dziennik i proces nadzorujący cofają wyciszenie po awarii.
* Aktualizacje z wyborem kanału i powrotem do poprzedniej wersji.
* Polski i angielski; można [dodać język](docs/LANGUAGES.md).

* **Pauza, nie tylko wyciszenie.** Po włączeniu „Pauzuj odtwarzacze podczas wyciszenia” muzyka i filmy widoczne
  w multimedialnych kontrolkach Windows zatrzymują się, gdy mówisz, i potem grają dalej. Domyślnie wyłączone.
  Programy wyłączone regułą grają dalej (nie dotyczy Firefoxa, który nie podaje swojej nazwy).

## Wymagania i instalacja

Windows 11 x64. Wersje dla Windows 10 22H2 i ARM64 są budowane, ale **nieprzetestowane**. Nie trzeba .NET ani administratora.

1. Pobierz `EvoMute-<version>-Setup-win-x64.exe` z [Releases](https://github.com/krzysztofautomatyk/EvoMute/releases). `EvoMute-<version>-Portable-win-x64.zip` działa bez instalacji, ale
   sam się nie aktualizuje.
2. Pliki **nie są podpisane**, więc Windows może ostrzec. Kontynuuj tylko, gdy pochodzą z tego repozytorium; porównaj
   `Get-FileHash <plik>` z `SHA256SUMS.txt`, potem **Więcej informacji > Uruchom mimo to**.
3. Jeśli masz wcześniejszy EvoMute z pliku `-setup.exe`, najpierw go odinstaluj.

**Pierwsze uruchomienie:** EvoMute pyta, kiedy wyciszać i których urządzeń użyć, i pozwala to sprawdzić. Można to pominąć
i uruchomić ponownie z *Ustawień*.

## Dlaczego nie ustawienie Windows?

Windows sam potrafi ściszyć inne dźwięki (*Ustawienia dźwięku > Więcej ustawień dźwięku > Komunikacja*). Działa to przez cały
czas, gdy pracuje program, który Windows uznaje za rozmowę, a nie wtedy, gdy mówisz, i program do dyktowania nie musi się do
nich zaliczać. EvoMute słucha Twojego głosu (albo pilnuje mikrofonu słuchawek), przywraca dokładnie to, co zmienił, i ma
reguły dla poszczególnych programów.

## Aplikacje, profile i gry

W *Aplikacje* widać programy z dźwiękiem; możesz dodać nazwę, plik lub wzorzec, np. `gra*`. Jest wyszukiwanie, filtr,
sortowanie, zaznaczanie wielu i przywracanie domyślnych. Reguły należą do aktywnego profilu. Program z jednym strumieniem
dźwięku nie rozdzieli muzyki i czatu głosowego.

* **Gry:** przypisz do profilu Gry programy, które mają go włączać.
* **StarCraft** i inne gry z czatem: reguła `StarCraft*` z działaniem *Wstrzymaj EvoMute, dopóki działa*. Niesprawdzone z grą.
* **Teams, Zoom, Discord:** *Nie wyciszaj podczas rozmów* jest domyślnie włączone. Gdy nagrywa przeglądarka, EvoMute pyta, czy
  to rozmowa; po potwierdzeniu nie wycisza, dopóki przeglądarka nagrywa.
* **Spotify:** *Ścisz do poziomu* ścisza tylko Spotify.

## Skróty i zasobnik

`Ctrl+Alt+M` włącza i wyłącza, `Ctrl+Alt+Shift+R` przywraca dźwięk i wstrzymuje. Pozostałe skróty możesz ustawić sam. Ikona
przy zegarze pokazuje stan, a jej menu przełącza profile, wstrzymuje i otwiera okno.

## Słuchawki Bluetooth

Gdy używany jest mikrofon słuchawek, Windows przełącza je w tryb rozmowy o słabej jakości i często potrzebuje kilku sekund na
powrót. EvoMute tego nie skróci; z wyzwalaczem *mikrofon słuchawek jest używany* utrzymuje ciszę do powrotu. Osobny mikrofon
omija problem.

## Aktualizacje i powrót

Zainstalowana kopia może sprawdzać [GitHub Releases](https://github.com/krzysztofautomatyk/EvoMute/releases): powiadamiaj (domyślnie), pobieraj, instaluj w bezczynności,
tylko na żądanie albo wyłączone; kanał stabilny lub beta. Przed instalacją dźwięk jest przywracany. *Przywróć poprzednią wersję*
cofa aktualizację, a wersja, która się nie uruchamia, jest cofana sama. Zainstalowana kopia sama zaktualizowała się z GitHuba
z 2.4.1 do 2.4.2 (jeden komputer).

## Prywatność, pomoc, dokumentacja i licencja

Co jest zapisywane: [PRIVACY.md](PRIVACY.md). Bezpieczeństwo: [SECURITY.md](SECURITY.md) i [UPDATE_ARCHITECTURE.md](UPDATE_ARCHITECTURE.md).
Dźwięk został wyciszony na stałe: [RECOVERY_GUIDE.md](RECOVERY_GUIDE.md).
Zgłoszenia: [GitHub Issues](https://github.com/krzysztofautomatyk/EvoMute/issues), [SUPPORT.md](SUPPORT.md).

Budowanie ze źródeł: [BUILD.md](BUILD.md). Zobacz także [ARCHITECTURE.md](ARCHITECTURE.md), [CONTRIBUTING.md](CONTRIBUTING.md),
[wyniki testów](docs/TEST_REPORT.md), [ROADMAP.md](ROADMAP.md) oraz [RELEASE.md](RELEASE.md) dla opiekunów projektu.

Licencja [MIT](LICENSE); składniki innych autorów: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
