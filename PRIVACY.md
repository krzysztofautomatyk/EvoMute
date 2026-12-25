# Privacy / Prywatność

## English

EvoMute analyses the microphone in this computer's memory to detect whether someone is speaking. Sound is neither recorded nor
played back, and what is said is not recognised. EvoMute has no account, advertising or telemetry.

**Updates** are the only thing that uses the network, and only in the installed application when a release address is built into
it, as in the released packages (a build you make yourself has none). It then asks GitHub for the list of releases at start and every few hours, and downloads a new
version when you choose so. As with any download, GitHub sees your IP address and the program that asks; EvoMute adds no data
about you, your settings or your audio. You can set updates to "Only when I ask" or turn them off.

### What is stored, where and for how long

Everything is in `%LOCALAPPDATA%\EvoMute` on your computer.

| File | Content | Kept |
|---|---|---|
| `settings.json`, `settings.before-update.json` | settings, profiles, application rules | until you delete them |
| `icons` | program icons and names, taken from the programs on this computer, and your own icons | up to 100, oldest removed; your own until you delete them |
| `paused.txt` | identifiers of the players EvoMute paused | until they play again, at most until the next start |
| `logs\evomute.log` | start and stop, device names, programs that use the microphone, errors; time, level and speech probability of every mute | up to about 10 MB, oldest removed |
| `recovery.json` | device and session identifiers (they include program paths) and the levels to restore | only while audio is changed |
| `headsets.txt` | identifiers of audio outputs that have played stereo, so that call mode is recognised; read only by EvoMute | until you delete it |
| `update.json`, `rollback` | last check, history, up to two previous program packages | until you delete them |
| `restart.request`, `restart.last` | that the program has to start again after it stopped responding, and when it last did | until the next such event |
| `languages` | translations you add | until you delete them |

A diagnostic report is created only when you ask for it and is never sent. Your Windows user name and computer name are removed;
device and application names are kept. Open the zip file before you share it.

The links in *About* open in your browser; EvoMute itself loads nothing from them.

**Deleting.** Uninstalling removes the program and **keeps** this folder; delete it yourself.

## Polski

EvoMute analizuje mikrofon w pamięci tego komputera, aby wykryć, czy ktoś mówi. Dźwięk nie jest nagrywany ani odtwarzany, a treść
wypowiedzi nie jest rozpoznawana. Program nie ma kont, reklam ani telemetrii.

Z sieci korzystają tylko **aktualizacje**, i to wyłącznie w zainstalowanej aplikacji, gdy wbudowano w nią adres wydań, jak w
opublikowanych paczkach (kompilacja zrobiona samodzielnie go nie ma). Pyta wtedy GitHub o listę wydań przy starcie i co kilka godzin, a nową wersję pobiera,
jeśli tak wybierzesz. Jak przy każdym pobieraniu GitHub widzi Twój adres IP i program, który pyta; EvoMute nie dodaje żadnych
danych o Tobie, ustawieniach ani dźwięku. Aktualizacje można ustawić na „Tylko na moje żądanie” albo wyłączyć.

Wszystko leży w `%LOCALAPPDATA%\EvoMute` na Twoim komputerze: ustawienia, profile i reguły (`settings.json`), ikony i nazwy programów z tego komputera, identyfikatory wstrzymanych odtwarzaczy (`paused.txt`, do ich
wznowienia), logi (do ok.
10 MB: uruchomienia, nazwy urządzeń i programów używających mikrofonu, błędy oraz czas, poziom i prawdopodobieństwo mowy każdego
wyciszenia), dane do przywrócenia dźwięku (`recovery.json`, tylko gdy dźwięk jest zmieniony), `headsets.txt` (identyfikatory
wyjść, które grały w stereo, żeby rozpoznać tryb rozmowy), stan aktualizacji i do dwóch poprzednich paczek (`update.json`,
`rollback`) oraz dodane tłumaczenia.

Raport diagnostyczny powstaje tylko na żądanie i nie jest nigdzie wysyłany. Nazwa użytkownika i komputera są z niego usuwane,
nazwy urządzeń i programów zostają. Odnośniki w *O programie* otwiera Twoja przeglądarka; EvoMute niczego z nich nie pobiera.

**Usuwanie.** Odinstalowanie usuwa program, ale **zostawia** ten folder; usuń go sam.
