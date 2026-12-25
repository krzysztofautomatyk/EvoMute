# Update security

## What protects an update today

* HTTPS to GitHub. No token or secret is in the program.
* The downloaded package must have the size and SHA-256 that the release feed announces; otherwise it is deleted.
* A feed of another program, processor or channel is refused. There is no automatic downgrade.
* Audio is restored before installation.
* The release workflow creates a draft, checks every file and records a build attestation.
* **A signature of each package, when a public key is built in** (`EvoMuteUpdatePublicKey`): ECDSA P-256 over the package id,
  version, size, SHA-256 and channel. The private key stays with the owner, outside GitHub. A release without a valid signature
  is refused before it is downloaded and again before it is installed. Signing replaces the feed files of the draft, so their
  build attestation no longer matches; the packages themselves are unchanged.

## What does not

* **No key exists yet, so released builds accept unsigned releases.** Until the owner creates one (RELEASE.md), the hash and
  the package come from the same place, and whoever controls the GitHub account or the repository can ship any program to every
  user who installs updates. There is no Authenticode certificate either.
* The program does not check the attestation. It is evidence for people, not an automatic protection.
* SmartScreen warns about the unsigned installer.

## What the owner should do

Two-factor authentication on the account, protected tags and branch, required review for workflow changes. Decide about code
signing (`vpk pack --signParams`) before making "install when idle" anything but a choice of the user.

## Authenticode

Needs a code signing certificate of the publisher (OV or EV, or a service such as Azure Trusted Signing), with the private key in
the service or on a token, never in the repository. `scripts/pack-velopack.ps1` signs when `EVOMUTE_SIGN_PARAMS` or
`EVOMUTE_AZURE_SIGN_FILE` is set. The program itself checks the release signature above, not Authenticode.

## Threats considered

| Threat | Today |
|---|---|
| Damaged or cut-off download | detected and deleted |
| Changed file on disk before install | detected |
| Attacker between the user and GitHub | HTTPS |
| Stolen GitHub account, after a release was signed | refused by builds that carry the public key, once there is one |
| Package exchanged in the draft **before** the owner signs it | **not detected**: `sign-release.ps1` signs what the draft holds. Compare the hashes with a build of your own first |
| An older signed release offered as new, or new ones held back | not detected; there is no downgrade below the installed version |
| The package kept for the way back, changed on disk | detected by `rollback.sha256` integrity manifest outside `rollback/` (same-user malware remains out of scope) |
| Malware already running as the user | out of scope; it can change the program directly |
