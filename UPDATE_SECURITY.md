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

## Publisher verification: what it needs

Not implemented, because it needs things only the owner can provide. Without them a check in the program would only look
like protection.

1. A code signing certificate issued to the publisher (an OV or EV certificate, or a signing service such as Azure Trusted
   Signing). The private key stays in the service or on a hardware token, never in the repository.
2. Signing in the build: `vpk pack --signParams` or `--azureTrustedSignFile` in `scripts/pack-velopack.ps1`, with the access
   given to the build as a secret.
3. A check in the program before it installs: the downloaded package's files carry a valid signature of that publisher.

## Threats considered

| Threat | Today |
|---|---|
| Damaged or cut-off download | detected and deleted |
| Changed file on disk before install | detected |
| Attacker between the user and GitHub | HTTPS |
| Stolen GitHub account or malicious workflow change | **not prevented** |
| Malware already running as the user | out of scope; it can change the program directly |
