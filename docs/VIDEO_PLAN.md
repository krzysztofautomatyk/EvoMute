# Plan filmu o EvoMute (2026-12-23)

Cel: w około minutę pokazać problem, jego koszt i to, co robi aplikacja. Wersje PL i EN mają te same obrazy.

## Historia

Ania dyktuje maila, a w słuchawkach (przewodowych, z osobnym mikrofonem) gra muzyka. Każde zdanie to pauza, mówienie, play.
Z EvoMute po prostu mówi: muzyka milknie, a po 1,2 s ciszy wraca.

Ta scena, bo aplikacja powstała dla słuchawek i dyktowania, problem słychać w kilka sekund i działa na domyślnych ustawieniach
(nasłuch, gdy inny program używa mikrofonu; tryb: całkowita cisza).

## Storyboard (~60 s, 1920x1080)

Stały element: pasek głośności muzyki w rogu. Drobny dopisek przez cały film: „Animacja poglądowa” / “Illustration”.

| Czas | Obraz | Lektor PL | Lektor EN | Napis PL / EN |
|---|---|---|---|---|
| 0–5 | Ania pracuje, gra muzyka | Dobra muzyka. Dobre tempo. | Good music. Good flow. | — |
| 5–14 | Zaczyna dyktować, urywa, szuka pauzy | — | — | Czekaj, muzyka… / Hang on, the music… |
| 14–21 | Pauza, play, pauza, play; licznik kliknięć | Chcesz coś powiedzieć? Najpierw pauza. Potem znów play. | Want to say something? Pause first. Then play. Again. | Pauza. Play. Pauza… / Pause. Play. Pause… |
| 21–26 | Logo i ikona przy zegarze | EvoMute robi to za Ciebie. | EvoMute handles that for you. | EvoMute |
| 26–38 | Ania dyktuje zdanie, pasek spada do zera, tekst pojawia się w mailu; po 1,2 s pasek wraca | — | — | Mówisz: cisza. Kończysz: wraca. / You talk: silence. You stop: it returns. |
| 38–45 | Trzy kafle trybów | Wycisz wszystko, tylko ścisz albo wybierz programy. | Mute it all, turn it down, or pick the apps. | Ty decydujesz / Your call |
| 45–52 | Fala mowy zostaje wewnątrz komputera | Mowa jest wykrywana na Twoim komputerze. Bez nagrywania, konta i telemetrii. | Speech is detected on your PC. No recording, no account, no telemetry. | Lokalnie / Stays local |
| 52–60 | Logo, adres repozytorium | EvoMute. Darmowy, z otwartym kodem. Mów, a muzyka poczeka. | EvoMute. Free and open source. You talk, your music waits. | Windows 11 · MIT · bez testów na prawdziwym sprzęcie / not yet tested on real hardware |

Dźwięk: w scenie 26–38 widz słyszy, jak muzyka znika i wraca. Lektor wtedy milczy, żeby było jasne, czyj głos ją wycisza.
Muzyka bez wokalu, syntezowana własnym skryptem.

Niema pętla 15–18 s do README: muzyka gra → Ania mówi i szuka pauzy → pasek sam spada → wraca → logo.

## Czego film nie mówi

* „Natychmiast” ani żadnych milisekund (opóźnienie 2.x na prawdziwym wyjściu nie zostało zmierzone).
* Że rozpoznaje Twój głos (reaguje na każdego, kto mówi obok), że pauzuje odtwarzacz (film pokazuje wyciszanie; pauzowanie to osobna opcja, domyślnie wyłączona) lub działa z głośnikami.
* Że działa w grach i rozmowach, ani że naprawia dźwięk Bluetooth.
* „Zero sieci” (aplikacja sprawdza aktualizacje).
* Cudzych logotypów (Spotify, Teams itd.).

Dostępność: napisy SRT z opisem dźwięku, kontrast co najmniej 4,5:1, bez błysków, sens czytelny bez dźwięku.

## Technika

HTML/CSS/SVG + GSAP → klatki z zainstalowanego Chrome przez `playwright-core` → `ffmpeg` (H.264, AAC). Lektor: Piper (lokalnie;
PL `gosia`, EN `kristin`) albo własne nagrania WAV. Pobrania: ok. 250–300 MB (pakiety i głosy). Kod w `video/`, gotowa pętla
i miniatura w `assets/video/`.

Odrzucone: Remotion (dobra alternatywa, ale cięższy), edge-tts (niejasne prawa do nagrań), ElevenLabs Free (tylko
niekomercyjnie). Licencje, rozmiary i wersje pochodzą z przeglądu sieci i nie zostały sprawdzone na tym komputerze.

## Etapy

1. Próbka lektora PL i EN (10 s) do akceptacji.
2. Animatik: wszystkie sceny bez dopracowania.
3. Pełny film PL i EN, napisy, pętla.
4. Ręczne sprawdzenie na sprzęcie, że wyciszenie i powrót wyglądają tak jak w filmie.
5. Publikacja (robi ją autor projektu).
