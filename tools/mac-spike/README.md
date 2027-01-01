# macOS spike

Throw-away program for the experiments E1, E2 and E6 in [MACOS_FEASIBILITY.md](../../MACOS_FEASIBILITY.md). It opens no microphone and
records nothing. Needs macOS 15 and the Xcode command line tools (`xcode-select --install`).

It was written on Windows and has **not been compiled or run yet**.

```sh
cd tools/mac-spike
swiftc -swift-version 5 -O main.swift -o spike
./spike outputs      # which outputs can be muted
./spike e1           # E1: mutes for moments, about 100 times
./spike watch 60     # E2 and E6: shows who records and what happens to the output
./spike restore      # if the sound ever stays away
```

**E1.** Set an audible volume, play music, run `e1` for each output: built-in, Bluetooth, HDMI. Leave the volume alone meanwhile.

**E2.** Run `watch`, then start and stop each dictation program several times, Apple Dictation included. Each start must appear as `RECORDS
START` or `APPLE DICTATION`. Then leave the Mac alone for an hour and see who records by itself.

**E6, first look.** Play music during E2. The `output` and `plays` lines show whether the dictation program mutes, lowers or pauses.

Started from Terminal, the program may use permissions of Terminal. Whether a program of its own needs any is a later test with a signed
`.app`.
