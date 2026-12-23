# Update security

## What protects an update today

* HTTPS to GitHub. No token or secret is in the program.
* The downloaded package must have the size and SHA-256 that the release feed announces; otherwise it is deleted.
* A feed of another program, processor or channel is refused. There is no automatic downgrade.
* Audio is restored before installation.
* The release workflow creates a draft, checks every file and records a build attestation.

## What does not

* **The packages are not signed.** No Authenticode certificate, no signature of the feed. The hash and the package come from the
  same place, so whoever controls the GitHub account or the repository can ship any program to every user who installs updates.
* The program does not check the attestation. It is evidence for people, not an automatic protection.
* SmartScreen warns about the unsigned installer.

## What the owner should do

Two-factor authentication on the account, protected tags and branch, required review for workflow changes. Decide about code
signing (`vpk pack --signParams`) before making "install when idle" anything but a choice of the user.

## Threats considered

| Threat | Today |
|---|---|
| Damaged or cut-off download | detected and deleted |
| Changed file on disk before install | detected |
| Attacker between the user and GitHub | HTTPS |
| Stolen GitHub account or malicious workflow change | **not prevented** |
| Malware already running as the user | out of scope; it can change the program directly |
