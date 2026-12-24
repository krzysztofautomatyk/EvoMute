# Third-party notices

EvoMute is MIT licensed (`LICENSE`). The components below keep their own licences. The full licence texts of what a release
contains are generated into `THIRD-PARTY-NOTICES.txt` by `scripts/compliance.ps1`, which fails on a licence that is not allowed.

## Shipped with the program

| Component | Version | Licence |
|---|---|---|
| WPF-UI, WPF-UI.Abstractions | 4.3.0 | MIT |
| CommunityToolkit.Mvvm | 8.4.2 | MIT |
| Velopack (library, `Setup.exe`, `Update.exe`) | 1.2.161 | MIT |
| Microsoft.Extensions.DependencyInjection and Logging | 11.0.1 | MIT |
| ONNX Runtime (including its native library) | 1.32.0 | MIT |
| System.Numerics.Tensors | 9.0.0 | MIT |
| Silero VAD model | 6.3 | MIT, `licenses/silero-vad.LICENSE.txt` |
| .NET and Windows Desktop runtime (self-contained) | 11.0 | Microsoft .NET Library License |

The installer (`Setup.exe`), `Update.exe` and the launcher in the portable zip are binaries of the Velopack package listed above.
The Velopack executables contain Rust libraries. Their licences are published by the Velopack project; they were
**not audited** here.

The logo and icons are drawn by `scripts/make-icons.ps1` in this repository. No font is shipped; Windows fonts are used.

## Used to build and test, not shipped

xunit.v3 (Apache-2.0), coverlet.MTP (MIT), the CycloneDX tool (Apache-2.0), vpk (MIT), WebRtcVadSharp in the benchmark tool
(MIT).
