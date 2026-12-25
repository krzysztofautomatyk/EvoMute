# 07 — Analiza konkurencyjna

Porównanie oparto na oficjalnej dokumentacji i publicznie dostępnych funkcjach konkurencyjnych narzędzi Windows (zweryfikowane w trakcie audytu).

| Kryterium | **EvoMute v3** | **EarTrumpet** | **Microsoft PowerToys** | **SoundVolumeView** (NirSoft) | **VoiceMeeter** (VB-Audio) | **Krisp** |
|---|---|---|---|---|---|---|
| Główny cel | Automatyczne wyciszanie/ściszanie/pauza podczas mowy lub użycia mikrofonu BT | Nowoczesny mikser głośności per aplikacja w tray | Zestaw narzędzi (m.in. *Video Conference Mute* — wyciszanie **mikrofonu i kamery**) | Narzędzie CLI/GUI do zarządzania poziomami i urządzeniami audio | Wirtualny mikser i routing audio | AI usuwanie szumów, echa, nagrywanie i transkrypcja spotkań |
| Detekcja mowy (lokalne VAD) | **Tak** (Silero VAD v6.3 ONNX w RAM) | Nie | Nie | Nie | Nie (gate/poziom) | Tak (przetwarzanie mowy AI) |
| Wyciszanie/ducking wyjścia podczas mówienia | **Tak** (`CompleteSilence`, `ApplicationMuting`, `AudioDucking`) | Nie (tylko ręczne) | Nie (wycisza wejście, nie muzykę) | Ręczne / skryptowe | Ręczne / routing | Nie (skupiony na mikrofonie/spotkaniu) |
| Pauzowanie odtwarzaczy (GSMTC) | **Tak** (opcjonalne, per reguła aplikacji) | Nie | Nie | Nie | Nie | Nie |
| Ochrona przed trwałym wyciszeniem po crashu | **Tak** (dziennik + watchdog + startup restore + 15/15 crash-test) | N/D | N/D | N/D | N/D | N/D |
| Reguły i profile per aplikacja | **Tak** (mute/duck/relative/exclude/suspend + auto-profile) | Nie | Nie | Profile przez pliki CLI | Złożony routing | Nie |
| Prywatność / offline / brak konta | **Tak** (0 kont, 0 telemetrii, sieć tylko aktualizacje) | **Tak** | **Tak** | **Tak** | **Tak** | Wymaga konta/subskrypcji |
| Podpis Authenticode / Microsoft Store | **Nie (luka P1)** | **Tak** (Store + podpis) | **Tak** (Store + winget + podpis) | Darmowe narzędzie standalone | Podpisane instalatory | **Tak** (podpis + komercyjny) |
| Licencja / model | MIT (open source, bezpłatny) | MIT (open source) | MIT (open source) | Freeware | Donationware | Freemium / SaaS |

## Wnioski produktowe

- **Wyraźna przewaga funkcjonalna EvoMute:** żadne z wymienionych bezpłatnych narzędzi systemowych nie łączy lokalnego, chroniącego prywatność **Silero VAD** z automatycznym wyciszaniem/duckingiem/pauzowaniem odtwarzaczy, regułami *suspend during game*, ochroną rozmów (Teams/Zoom/Discord) i architekturą bezpieczeństwa `journal + watchdog`.
- **Największa luka wizerunkowa względem konkurencji klasy premium (PowerToys, EarTrumpet, Krisp):** brak **podpisu Authenticode** (ostrzeżenia SmartScreen) oraz brak obecności w **Microsoft Store** i **winget**.
- **Rekomendacja v3.1:** po uzyskaniu certyfikatu podpisu i klucza wydań ECDSA P-256 — publikacja manifestu `winget` (`scripts/winget-manifest.ps1`), rozważenie projektu MSIX dla Microsoft Store oraz dodanie telemetrii opt-out? **Nie** — zachować wyróżnik 100% prywatności (offline by design).
