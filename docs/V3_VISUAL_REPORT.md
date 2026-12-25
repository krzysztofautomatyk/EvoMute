# EvoMute 3.0: comparison with the approved picture

MASTER.webp (1104 x 948) against our window drawn at 100 % with the same texts and levels, both placed at 13, 10.
Left MASTER, right 3.0:

![MASTER and 3.0](v3/master-and-3.0.png)

| Element (first and last pixel, x) | MASTER | 3.0 |
|---|---|---|
| Page title | 309 to 405 | 310 to 404 |
| Title of the state | 361 to 575 | 360 to 578 |
| Text below it | 325 to 669 | 325 to 675 |
| Wave: bars, extent, height | 51, 325 to 1051, 99 | 51, 324 to 1050, 100 |
| Profile name | 1000 to 1052 | 1001 to 1052 |
| "Test automatyki" | 425 to 565 | 424 to 566 |
| Cards, y | 186-487, 504-659, 675-793, 810-860 | the same |

Vertical positions of the texts differ by 0 to 3 pixels. Texts are up to 6 pixels wider, because 3.0 uses Segoe UI Variable, the font the
contract names. Colours are those of `tokens.json`, 1 to 2 steps from the pixels of MASTER.

**Different on purpose** (reasons in `DECISIONS.md` D21): the line that says whether EvoMute listens, "Wycisz teraz", the corners of the
window, opacity of the bars by loudness.

## States

![Six states in two themes](v3/states.png)

These are drawn by the real window with simulated engine states: no microphone was connected to this computer.

## Before and after

Real windows on this computer; the application list with sample data.

![Overview](v3/before-after-overview.png)
![Applications](v3/before-after-applications.png)
![Settings](v3/before-after-settings.png)

## Regression

`ContractTests.The_pages_look_as_approved` compares 28 pictures in `tests/EvoMute.Wpf.Tests/Baselines` and fails when more than 0.04 % of
the pixels change. After a wanted change: `EVOMUTE_ACCEPT=1`, look, commit. `scripts/capture-ui.ps1` captures the running program.
