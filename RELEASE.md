# Releasing (for the owner of the repository)

The tag check against the release branch, the packaged-program test and `-ForOneRelease` with one-job runners are newer than the
last published release and have **not run on GitHub yet**.

## Once, before the first release

1. Create the public repository and push. Enable Issues and private vulnerability reporting.
2. Set the public Git identity you want in the history.
3. Protect `main` and require the CI checks. A repository of an organisation needs a `GITLEAKS_LICENSE` secret.

The release address needs no configuration: the workflow builds it from the repository it runs in
(`-p:EvoMuteUpdateRepository=https://github.com/<owner>/<repository>`). A build without it never looks for updates.

## Publish a version

Releases are built on your own computer (`pwsh scripts/setup-runner.ps1 -ForOneRelease`, start it before pushing the tag). The
tagged commit must be on `main`, or on the branch named by the repository variable `RELEASE_BRANCH`.

1. Set `<Version>` in `Directory.Build.props`, for example `2.0.0-beta.2`. It is the only place.
2. Add a section `## <version>` to `CHANGELOG.md`; it becomes the release notes, also inside the program.
3. Commit, then tag and push:

   ```powershell
   git tag v2.0.0-beta.2
   git push origin main v2.0.0-beta.2
   ```

4. The `Release` workflow builds, tests and creates a **draft** release. Download its installer and try it.
5. With a signing key (see below), sign the draft first: `pwsh scripts/sign-release.ps1 -Tag v2.0.0-beta.2 -Key <key.pem>`.
   Then press **Publish release**. Only now can programs see it; feed and packages appear together.
6. The `Verify published release` workflow downloads it and asks Velopack to find the new version.

## Signing releases

A signature shows that a release comes from the holder of your key, not only from the GitHub account. It is separate from
Authenticode: Windows still warns about unsigned files.

Once:

1. `dotnet run --project tools/EvoMute.Sign -- new-key <path outside the repository>.pem` and type a password of at least 12
   characters. Keep the file and the password somewhere safe and backed up; do not put either on GitHub.
2. Put the printed public key into `EvoMuteUpdatePublicKey` in `Directory.Build.props`.

From then on every release has to be signed (step 5 above) before it is published: programs built with the key refuse an
unsigned one. A lost key means that installed programs cannot be updated any more; users would have to install by hand.
Copies that are already installed without a key take signed releases as before.

## winget

After publishing: `pwsh scripts/winget-manifest.ps1 -Version <version>` writes the manifest from the installers in
`artifacts/release` (or those fetched with `gh release download`). Check it with `winget validate` and send it to
`microsoft/winget-pkgs` yourself.

## Beta and stable

| Version | Release on GitHub | Channel feeds | Who gets it |
|---|---|---|---|
| `2.0.0-beta.2`, `2.0.0-rc.1` | pre-release | `win-*-beta` | users of the beta channel |
| `2.0.0` | normal release | `win-*-stable` and `win-*-beta` | everybody |

Do not publish a stable version before the items of `MANUAL_TEST_PLAN.md` that you claim have passed.

## Withdraw a bad release

1. Delete the release, or turn it back into a draft. Programs stop offering it.
2. Publish a **higher** version with the fix. Programs never downgrade by themselves, so deleting does not undo installations.
3. Users who have it can press "Restore previous version" on the Updates screen. A version that does not start is undone by the
   program itself after two attempts.

## Offer an earlier version

Every published release keeps its installer. Link to that release page. Installing an older `Setup.exe` over a newer one keeps
the settings, but an older version drops settings it does not know.

## Rebuild a release

Check out the tag and run `pwsh scripts/publish.ps1 -UpdateRepository <address>`. Dependencies are locked; the files are not
guaranteed to be byte-identical, so never replace published assets with rebuilt ones.

## Check and diagnose updates

* `SHA256SUMS.txt` and `scripts/verify-release.ps1` check downloaded assets.
* `gh attestation verify <file> --repo <owner>/<repository>` shows which workflow built it.
* In the program: the Updates screen shows the last check and history; `%LOCALAPPDATA%\EvoMute\logs\evomute.log` has the reason
  of a failure; `%LOCALAPPDATA%\EvoMute\update.json` the state.
* "No update found" on a new release: is it published, is the channel right, does it contain `releases.win-<arch>-<channel>.json`?
