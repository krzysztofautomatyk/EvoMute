# EvoMute: przewodnik użytkownika

[English](USER_GUIDE.md)

## Co i kiedy się dzieje

O tym decyduje **Tryb działania** na Przeglądzie albo **Automatyka > Wyzwalanie**. „Jak działa automatyka” na stronie Automatyka
pokazuje kroki dla Twoich bieżących ustawień.

### „Gdy mówię”

1. EvoMute słucha mikrofonu: tylko gdy inny program go używa (np. dyktowanie) albo cały czas, zależnie od ustawienia
   „Nasłuchuj tylko podczas używania mikrofonu”. Przy otwartym oknie EvoMute słucha zawsze.
2. Gdy zaczniesz mówić, dźwięk zostaje wyciszony lub ściszony.
3. Gdy zamilkniesz na czas „Czas powrotu dźwięku” (domyślnie 1200 ms), dźwięk wraca.

### „Gdy używam mikrofonu Bluetooth”

1. EvoMute **nie słucha** mikrofonu. Dlatego na stronie Przegląd nie ma wtedy poziomu mikrofonu ani wykrywania mowy.
2. Gdy inny program otworzy mikrofon **słuchawek Bluetooth**, dźwięk zostaje wyciszony. Mikrofon przewodowy lub w laptopie
   tego nie uruchamia.
3. Gdy program zwolni mikrofon i słuchawki wrócą do dobrej jakości (zwykle ok. 5 s), dźwięk wraca.

W obu trybach włączone „Nie wyciszaj podczas rozmów” sprawia, że w trakcie rozmowy w Teams, Zoom, Discord i podobnych nic nie
jest wyciszane. Discord do czatu głosowego w grze też się tu liczy.

## Pierwsze uruchomienie

Cztery kroki: kiedy wyciszać, urządzenia, test, gotowe. *Pomiń konfigurację* zostawia to, co już wybrano. *Ustawienia > Uruchom
konfigurację ponownie* przywraca kroki; nic się nie zmienia, dopóki sam tego nie zmienisz.

## Rozmowy w przeglądarce

Gdy nagrywa przeglądarka, EvoMute nie może wiedzieć, czy to rozmowa, czy dyktowanie, więc pyta. Kliknij dymek (albo
*To jest rozmowa: nie wyciszaj* w menu ikony), a nie będzie wyciszać, dopóki przeglądarka nagrywa. Pytanie można wyłączyć
w *Automatyce*.

## Dopasowanie do głosu

*Automatyka > Ustawienia zaawansowane > Dopasuj do mojego głosu*: mów normalnie przez 5 sekund. Dźwięki wyraźnie
cichsze od Twojego głosu będą pomijane.

## Ustawienia zaawansowane

Na końcu stron *Automatyka* i *Urządzenia* jest karta *Ustawienia zaawansowane* z suwakami, których większość osób nie potrzebuje.
*Skróty klawiszowe*, *Diagnostyka*, *Aktualizacje* i *O programie* są na dole *Ustawień*.

## Głośniki

EvoMute jest przeznaczony do słuchawek. Gdy cztery razy z rzędu wycisza tuż po przywróceniu dźwięku, uznaje, że głośniki
trafiają do mikrofonu, na dwie minuty przestaje wyciszać sam i mówi o tym.

## Skróty klawiszowe

*Ustawienia > Skróty klawiszowe*: wybierz wiersz i naciśnij klawisze. Backspace lub *Usuń* kasuje skrót, Esc niczego nie zmienia.
Ctrl+Alt z A, C, E, L, N, O, S, X lub Z nie może być skrótem: na wielu klawiaturach tak wpisuje się litery z AltGr.

## Nie widzę, żeby paski się ruszały

Wiersz pod kropkami mówi, że EvoMute nie nasłuchuje; powód podaje *Ustawienia > Diagnostyka > Silnik audio*: EvoMute jest wyłączone
lub wstrzymane, trwa rozmowa albo wyzwala mikrofon Bluetooth.

## Tryby wyciszania (Urządzenia > Tryb wyciszenia)

| Tryb | Co robi |
|---|---|
| Całkowita cisza | wycisza całe wyjście audio |
| Wybrane aplikacje | wycisza aplikacje po kolei, zgodnie z regułami |
| Ściszenie | zmniejsza głośność do ustawionej wartości |

Reguły ze strony **Aplikacje** pozwalają na przykład nigdy nie wyciszać jednego programu.

## Profile

Profil to zapamiętany zestaw: mikrofon, wyjście, wyzwalacz, tryb, czułość, czasy i reguły aplikacji. Język, motyw, skróty i
aktualizacje są wspólne dla wszystkich profili.

* Zmiana ustawienia zawsze zmienia **aktywny** profil.
* Wbudowane profile (Domyślny, Gry, Praca, Spotkania, Transmisja) nie mają własnych reguł. Dopóki któregoś nie użyjesz, ma
  ustawienia Domyślnego. Nie można ich usunąć ani przemianować.
* **Aktywuj** przełącza profil teraz. **Używaj po uruchomieniu** wybiera profil na start.
* **Programy aktywujące profil** to nazwy programów po przecinku, np. `StarCraft*, obs64` (`*` zastępuje dowolny ciąg).
  Gdy taki program działa, profil włącza się sam; po zamknięciu wraca poprzedni. Jeśli w tym czasie wybierzesz inny profil
  ręcznie, Twój wybór zostaje. Pole zapisuje się po kliknięciu poza nim.

Profil potrzebny jest tylko wtedy, gdy chcesz innych ustawień np. do gry niż do dyktowania. W przeciwnym razie zostaw Domyślny.

## Powiadomienia o problemach (Ustawienia)

Dymek przy zegarze informuje, że coś przeszkadza w działaniu: brak mikrofonu lub dostępu do niego, odłączone wyjście audio,
błąd programu; także o nowej wersji. Ostrzeżenie o wyciszeniu dłuższym niż 10 minut pojawia się zawsze, nawet po wyłączeniu tej
opcji.
