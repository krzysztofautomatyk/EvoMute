## What and why

## Checks

- [ ] A test failed before the change and passes now, or the change needs none (say why).
- [ ] `dotnet build EvoMute.slnx -c Release` and the tests of `BUILD.md` pass.
- [ ] Audio cannot stay muted on any new path.
- [ ] New interface texts are in `en.json` and `pl.json`.
- [ ] New dependencies pass `scripts/compliance.ps1`; lock files are committed.

## Not verified
