# EvoMute 3.0: independent reviews

2026-12-25. Four read-only reviews by separate AI agents that did not write the code. They are no substitute for people using the
program, a screen reader user or a security firm.

| Review | Critical | High | Medium | Low |
|---|---|---|---|---|
| Code correctness | 0 | 0 | 2 | 5 |
| Design and accessibility | 0 | 4 | 7 | 4 |
| Reliability, updates, Store | 0 | 3 | 3 | 4 |
| Final review of the fixes | 0 | 0 | 1 | 6 |

## High findings

| Finding | State |
|---|---|
| Leaving while Windows does not answer could keep the process alive and the sound muted | fixed, D24; the final `Kill` itself was not tried with a real hang |
| The sound card claimed a state nobody had measured | fixed: read from Windows once a second |
| "Waiting for dictation" while the open window listens | fixed: a line says that this window listens |
| An empty meter looked full in contrast themes | fixed, with a test |
| The history claimed that a missing entry clears EvoMute | fixed |
| Releases carry no signature of the publisher | **open, owner**: key (`RELEASE.md`); the Updates page says so |
| Signing trusts what the draft on GitHub holds | **open** before a key is used; `UPDATE_SECURITY.md` corrected |

## Medium and low

Fixed: missing output shown as "muted"; one closed application hiding the state; "Restore" turning into "Mute" under the pointer; journal
of an earlier process nobody owned; focus lost on pages inside Settings; the setup test passing without a test; selection in contrast
themes; renaming away from the profile; cut texts in narrow windows; Esc in dialogs and in the shortcut recorder; own mute blamed on
the user for a second; a typed name going to another profile; privacy text; title cache; wording.

Left as they are: changes on devices that stay away longer than 30 days are given up (now in `RECOVERY_GUIDE.md`); the kept older package
is not checked before going back (needs the user's own rights); the history has mutes only; "Test automatyki" is the approved label,
its tool tip says what it does not test.

## Scores

By the author of the change from the evidence above, not by users. Specification: 6.8 before, 9.2 wished for.

| Area | Score | What is missing |
|---|---|---|
| Fidelity to MASTER | 9.5 | font width, one more line |
| Information, states, errors | 9 | history without errors |
| Accessibility | 8 | Narrator and a real contrast theme not tried by a person |
| Reliability of the audio in software | 9 | - |
| Validation on hardware | 4 | microphone, Bluetooth, calls, sleep |
| Distribution | 6 | signature, certificate, Store |
