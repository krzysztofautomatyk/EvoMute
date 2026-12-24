# Contributing

Thank you. Bug reports from real headsets and programs are as useful as code.

## Before you start

* Open an issue for anything larger than a small fix, so that the work is not done twice.
* Build and test as in [BUILD.md](BUILD.md). Warnings are errors.

## Rules of this code base

* **Audio must never stay muted.** Write the journal before changing the system, and undo on every exit path.
* The user's own volume and mute changes always win over a restore.
* Only the coordinator's worker thread touches the state machine, the detector and `VolumeController`.
* Network code only in `src/EvoMute.Updates.Velopack`. No audio on disk, no microphone playback.
* The method order in `CoreAudioInterop.cs` is the COM vtable order.
* A change in behaviour comes with a test that failed before it.
* Interface texts go to `src/EvoMute.Infrastructure/Languages/en.json` and `pl.json`; see [docs/LANGUAGES.md](docs/LANGUAGES.md).
* Record only measured results; mark everything else NOT VERIFIED.

A dependency needs a permissive licence that `scripts/compliance.ps1` accepts. Commit the changed `packages.lock.json`.

Contributions are accepted under the MIT licence of this project.
