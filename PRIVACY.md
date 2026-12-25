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
| `settings.json`, `settings.before-update.json`, `settings.json.bad` | settings, profiles, application rules, and backups from updates or unreadable files | until you delete them |
| `icons` | program icons and names, taken from the programs on this computer, and your own icons | up to 100, oldest removed; your own until you delete them |
| `paused.txt` | Windows media session identifiers of the players EvoMute paused (for desktop players, this may include executable paths or AUMIDs) | until they play again, at most until the next start |
| `logs\evomute.log` | start and stop, device names, programs that use the microphone, errors; time, call/speech timing metadata, level and speech probability of every mute (never audio samples) | up to about 10 MB, oldest removed |
| `recovery.json` | device and session identifiers (they include program paths) and the levels to restore | only while audio is changed |
| `headsets.txt` | identifiers of audio outputs that have played stereo, so that call mode is recognised; read only by EvoMute | until you delete it |
| `update.json`, `rollback`, `rollback.sha256` | last check, history, up to two previous program packages and their SHA-256 integrity manifest | until you delete them |
| `restart.request`, `restart.last` | that the program has to start again after it stopped responding, and when it last did | until the next such event |
| `languages` | translations you add | until you delete them |
| `migrated-from-voicemute` | marker that one-time migration from VoiceMute 1.x has run | until you delete it |

When installed with Velopack, the updater also writes `Velopack.log` in the application's installation folder (`%LOCALAPPDATA%\EvoMuteApp`).

A diagnostic report is created only when you ask for it and is never sent. The zip contains `report.txt`, `settings.json`, `update.json`, and `evomute*.log`. Your Windows user name, domain name, and computer name are removed (including JSON-escaped forms and profile paths with forward or back slashes);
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

Wszystko leży w `%LOCALAPPDATA%\EvoMute` na Twoim komputerze: ustawienia, profile i reguły (`settings.json`, kopia przed aktualizacją `settings.before-update.json` i kopia uszkodzonego pliku `settings.json.bad`), ikony i nazwy programów z tego komputera (`icons`), identyfikatory sesji multimedialnych wstrzymanych odtwarzaczy (`paused.txt`, do ich wznowienia — dla aplikacji desktopowych mogą zawierać ścieżki plików wykonywalnych lub AUMID), logi (`logs\evomute.log`, do ok. 10 MB: uruchomienia, nazwy urządzeń i programów używających mikrofonu, błędy oraz czas, metadane rozmów/mowy, poziom i prawdopodobieństwo mowy każdego wyciszenia — nigdy próbek audio), dane do przywrócenia dźwięku (`recovery.json`, tylko gdy dźwięk jest zmieniony), `headsets.txt` (identyfikatory wyjść, które grały w stereo, żeby rozpoznać tryb rozmowy), stan aktualizacji, do dwóch poprzednich paczek i ich manifest integralności SHA-256 (`update.json`, `rollback`, `rollback.sha256`), znaczniki ponownego uruchomienia po zawieszeniu (`restart.request`, `restart.last`), znacznik jednorazowej migracji (`migrated-from-voicemute`) oraz dodane tłumaczenia (`languages`). W katalogu instalacji Velopack (`%LOCALAPPDATA%\EvoMuteApp`) zapisywany jest również `Velopack.log`.

Raport diagnostyczny powstaje tylko na żądanie i nie jest nigdzie wysyłany. Archiwum zip zawiera `report.txt`, `settings.json`, `update.json` i pliki `evomute*.log`. Nazwa użytkownika, domena Windows i nazwa komputera są z niego usuwane (także w zapisie ucieczkowym JSON oraz ścieżkach z ukośnikiem `/` i `\`); nazwy urządzeń i programów zostają. Odnośniki w *O programie* otwiera Twoja przeglądarka; EvoMute niczego z nich nie pobiera.

**Usuwanie.** Odinstalowanie usuwa program, ale **zostawia** ten folder; usuń go sam.
