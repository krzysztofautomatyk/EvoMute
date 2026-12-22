# Przed sprzedażą

Stan na 22.12.2026. To nie jest porada prawna. Źródła odczytano tego dnia.

## Konkurencja

| Produkt | Różnica | Cena |
|---|---|---|
| [VoiceDucker](https://github.com/umbertotechnopreneur/VoiceDucker) (Windows) | najbliższy rywal: ścisza wybrane aplikacje, gdy mówisz | ZIP za darmo, Store 1,99 USD |
| [cphillips83/VoiceMute](https://github.com/cphillips83/VoiceMute) (Windows) | **ta sama nazwa**, wycisza głośniki przy klawiszu dyktowania | za darmo |
| [EasyHFP](https://github.com/turjay/EasyHFP), [StereoKeeper](https://github.com/Avazbek22/StereoKeeper) (Windows) | zarządzają trybem słuchawek, bez wyciszania muzyki | za darmo |
| [AudioDucker](https://audioducker.com) (macOS) | także pauza odtwarzacza | 10 USD |
| [AutoGoose](https://zen-ben.itch.io/autogoose) (Windows) | reaguje na użycie mikrofonu | dowolna |
| [Wispr Flow](https://wisprflow.ai/pricing) | wycisza tylko przy własnym dyktowaniu | Pro 15 USD/mies. |
| [Windows](https://learn.microsoft.com/en-us/windows/win32/coreaudio/stream-attenuation) | ścisza podczas rozmów, nie wypowiedzi | wbudowane |

Wyróżniki: model mowy, widoczny powód wyciszenia, przywracanie dźwięku po awarii, praca lokalna.
Rekomendacja: najpierw darmowa beta, potem 30 dni próby i ok. 4,99 USD jednorazowo.

## Tylko właściciel może to zrobić

1. **Testy na ludziach**: dyktowanie przy muzyce, 24 godziny, uśpienie, kilka zestawów słuchawek (TEST_PLAN.md).
2. **Podpis cyfrowy** albo Microsoft Store (MSIX podpisuje Microsoft; pakiet wymaga osobnego przygotowania i testów).
   [Możliwości](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options)
3. **Dane sprzedawcy, licencja (EULA), regulamin** od prawnika. LICENSE.txt nadal zastrzega wszystkie prawa. EULA musi uwzględnić
   warunki licencji .NET dla Windows (THIRD-PARTY-NOTICES.txt).
4. **Prawo konsumenckie**: informacje przed zakupem, 14 dni na odstąpienie, zgodność i aktualizacje.
5. **Cyber Resilience Act**: [zgłaszanie](https://digital-strategy.ec.europa.eu/en/policies/cra-reporting) wykorzystywanych podatności
   obowiązuje od 11.09.2026, główne obowiązki od 11.12.2027.
6. **Adres pomocy i zgłaszania luk**; dopisać do SECURITY.md i okna "O programie".
7. **Inno Setup**: autorzy proszą firmy o [zakup licencji](https://jrsoftware.org/isorder.php).

## Następne funkcje według wpływu na sprzedaż

1. Ściszanie (nie tylko wyciszanie) wybranych aplikacji.
2. Pauza odtwarzacza, ważna przy podcastach.
3. Dobór czułości podczas pierwszego uruchomienia.
4. Informacja o nowej wersji, tylko za zgodą użytkownika.
