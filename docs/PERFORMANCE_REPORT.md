# Performance report, EvoMute 2.2.0

2026-12-23, Windows 11 Pro 10.0.22631, x64, .NET SDK 11.0.100. Measured during the final audit on the published
`EvoMute-2.2.0-Portable-win-x64.zip` (hash equal to the GitHub asset). Automatic muting off, own instance name and data folder;
no output was muted. One computer, one run. A test installation (`EvoMuteTest`) was running on the same machine.

## Application (`scripts/bench-app.ps1`)

| Measure | Result | Target | Status |
|---|---|---|---|
| Start to window, 5 starts | median 1903 ms (1519-2456) | none set | PASS |
| Idle in the tray, CPU in 60 s | 234 ms of one core (0.4 %) | < 1 % | PASS |
| Private memory, program + watchdog | 40.9 + 8.8 MB | < 100 MB | PASS |
| Working set, program / watchdog | 109.4 / 31.2 MB | < 100 MB | FAIL |

## Detector (`EvoMute.Bench vad`, generated speech and noise, Silero 0.65, activation 60 ms)

| Measure | Result |
|---|---|
| Speech onset to decision, audio time | p50 62-84 ms, p95 106-202 ms |
| Missed utterances | 0 of 40 in every condition |
| False mutes per minute | 0.0 (noise, keyboard, cough); 0.5 (instrumental music) |
| Cost | 276 us per 32 ms frame, 0.86 % of one core |

The p95 target of 150 ms is exceeded in quiet speech, white noise and music conditions (192-202 ms) in audio time.

## Not measured

| Area | Status |
|---|---|
| Mute and restore latency of 2.x on a real output (`EvoMute.Bench latency` mutes it) | PENDING MANUAL VALIDATION |
| CPU while listening to a real microphone; with automation enabled | PENDING MANUAL VALIDATION |
| Application rules with session enumeration under load | PENDING MANUAL VALIDATION |
| 24 h stability, memory growth of the 2.x builds (the last run was 1.x) | PENDING MANUAL VALIDATION |
| ARM64 at run time | PENDING MANUAL VALIDATION |

## Code observations (reviewer, not measured)

The Applications screen enumerates sessions and processes on the UI thread at every window open, extracts icons inside a binding
getter and rebuilds all rows on each search keystroke without virtualization (`ApplicationsViewModel.cs:204,282-306`).
