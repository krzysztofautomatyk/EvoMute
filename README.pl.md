# VoiceMute

*[English](README.md)*

Wycisza muzykę, gdy mówisz do mikrofonu, i przywraca ją, gdy skończysz. Działa w zasobniku systemowym Windows, niezależnie od
tego, w jakiej aplikacji dyktujesz. Mikrofon jest analizowany tylko w pamięci komputera: bez internetu, nagrań i kont.

## Instalacja

1. Uruchom `VoiceMute-1.4.0-x64-setup.exe` (sprawdzony na Windows 11; Windows 10 22H2 i instalator `arm64` nie były testowane). Uprawnienia administratora i .NET nie są potrzebne.
2. Pliki nie mają podpisu cyfrowego, więc SmartScreen może wyświetlić ostrzeżenie. Sumę kontrolną sprawdzisz poleceniem
   `Get-FileHash <plik>` i porównasz z `SHA256SUMS.txt`.
3. Po instalacji otworzy się okno ustawień. Wybierz mikrofon i powiedz coś: wskaźnik powinien pokazać "Wykryto mowę".

Aktualizacja: uruchom nowszy instalator. Sam zamknie działający program.
Deinstalacja: Ustawienia Windows > Aplikacje > VoiceMute. Program zapyta, czy usunąć też ustawienia i logi.
Wersja portable: rozpakuj zip i uruchom `VoiceMute.exe`. Przed usunięciem folderu wyłącz "Uruchamiaj z Windows".

## Mikrofon słuchawek Bluetooth

Gdy jakikolwiek program używa mikrofonu słuchawek Bluetooth, słuchawki przechodzą w tryb rozmowy i **muzyka brzmi wyraźnie
gorzej**. Dlatego VoiceMute domyślnie otwiera mikrofon tylko wtedy, gdy robi to inny program, na przykład podczas dyktowania. W tym
czasie jakość i tak spada; to ograniczenie Bluetooth (A2DP/HFP), którego program nie obejdzie. Najlepszy zestaw: słuchawki Bluetooth do słuchania i mikrofon USB, laptopa lub kamery.

## Używanie

| Ikona | Znaczenie |
|---|---|
| zielone koło z paskami | nasłuchuje |
| pomarańczowy kwadrat z X | wykryto mowę, dźwięk wyciszony |
| zielony pierścień z kropką | gotowy, mikrofon zamknięty |
| szary pierścień z kreską | wyłączone |
| czerwony trójkąt z wykrzyknikiem | brak mikrofonu lub błąd |

Dwuklik otwiera ustawienia, prawy przycisk menu, a `Ctrl+Alt+M` włącza i wyłącza program. Windows może schować nową ikonę pod
strzałką obok zegara; przeciągnij ją na pasek, aby była zawsze widoczna.

**Wyciszaj, gdy:** *mówię* reaguje na wykrytą mowę. *Mikrofon słuchawek jest używany* wycisza na cały czas, gdy jakiś program używa
mikrofonu słuchawek Bluetooth, a potem aż słuchawki odzyskają dobrą jakość, zwykle po ok. 5 s; tego czasu program nie może skrócić.

**Rozmowy:** podczas rozmów w Teams, Zoom, Discord i podobnych programach VoiceMute nic nie robi, więc słyszysz rozmówcę. Listę
znajdziesz w "Zaawansowane". Rozmowy w przeglądarce nie rozpozna: najpierw wyłącz go skrótem `Ctrl+Alt+M`.

**Głośniki:** program jest do słuchawek. Głosy z muzyki granej przez głośniki mogą go uruchamiać.

**Tryby:** *Całkowita cisza* wycisza całe wyjście, *Wybrane aplikacje* tylko zaznaczone programy, *Ściszenie* obniża głośność do
ustawionego poziomu.

## Rozwiązywanie problemów

* **Dźwięk pozostał wyciszony** (np. po zaniku zasilania): uruchom VoiceMute ponownie albo wyłącz wyciszenie w Windows.
* **Program nie słyszy:** Ustawienia Windows > Prywatność > Mikrofon > zezwól aplikacjom klasycznym.
* **Nie wycisza, gdy mówię:** domyślnie działa tylko, gdy inny program używa mikrofonu. Aby reagował zawsze, odznacz "Nasłuchuj
  tylko, gdy inny program używa mikrofonu".
* **Dźwięk zanika, a nie wiesz dlaczego:** "Ostatnie wyciszenia" w ustawieniach pokazują każde wyciszenie. Brak wpisu oznacza inną
  przyczynę.
* **Zgłoszenie problemu:** "Zapisz raport diagnostyczny..." tworzy plik zip z pełnymi logami, bez dźwięku i nazwy użytkownika.
* **Wycisza bez powodu:** zmniejsz czułość lub zwiększ "Wycisz po". Reaguje też na inne osoby i śpiew z głośników, bo wykrywa
  mowę, a nie konkretnego mówcę.
* **Wycisza za późno:** zwiększ czułość lub zmniejsz "Wycisz po".
* **Początek słowa słychać z muzyką:** to normalne, wykrycie mowy trwa ułamek sekundy.

Ustawienia i logi: `%LOCALAPPDATA%\VoiceMute`.

## Języki

Polski i angielski są wbudowane. Kolejne dodasz przyciskiem "Dodaj język..."; opis: [docs/LANGUAGES.md](docs/LANGUAGES.md).

## Dla programistów

Wymagany .NET SDK 11. Polecenia są w [CLAUDE.md](CLAUDE.md), projekt w [ARCHITECTURE.md](ARCHITECTURE.md), wyniki pomiarów w
[docs/TEST_REPORT.md](docs/TEST_REPORT.md), a stan wymagań w [REQUIREMENTS.md](REQUIREMENTS.md).
