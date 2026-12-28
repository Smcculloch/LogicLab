# Releasing LogicLab

## Publish a new version

1. Make sure `main` is green (the **CI** workflow runs the tests on Windows and Linux on every push).
2. Tag the commit and push the tag:

   ```sh
   git tag v1.0.0
   git push origin v1.0.0
   ```

3. The **Release** workflow tests, builds and publishes a GitHub Release containing:

   | File | What it is |
   | --- | --- |
   | `LogicLab-1.0.0-win-x64-setup.exe` | Windows installer (Start menu, uninstaller, `.logic` file association) |
   | `LogicLab-1.0.0-win-x64-portable.zip` | Windows, no install: unzip and run `LogicLab.exe` |
   | `LogicLab-1.0.0-linux-x64.tar.gz` | Linux single executable |
   | `SHA256SUMS.txt` | Checksums |

   Tags with a suffix (`v1.1.0-beta`) are published as pre-releases.

To try the build without publishing anything, open **Actions > Release > Run workflow**. The files appear as
downloadable artifacts on the run page.

The installer is per user by default (no admin rights, installs to `%LOCALAPPDATA%\Programs\LogicLab`).
Silent install: `LogicLab-1.0.0-win-x64-setup.exe /VERYSILENT /CURRENTUSER` (or `/ALLUSERS`).

## winget (not supported for now)

LogicLab is not on winget, and nothing is sent there: the release workflow skips that step while there is no
`WINGET_TOKEN` secret. This is how to start, should that change.

winget doesn't host files; it reads a manifest in Microsoft's
[winget-pkgs](https://github.com/microsoft/winget-pkgs) repository that points at the installer on the
GitHub Release. The release download link must be public, so the repository must be public.

### First submission (once)

After the first release is published:

```powershell
winget install Microsoft.WingetCreate
wingetcreate new https://github.com/Smcculloch/LogicLab/releases/download/v1.0.0/LogicLab-1.0.0-win-x64-setup.exe
```

Answer the prompts (use package identifier `StephenMcCulloch.LogicLab`, publisher `Stephen McCulloch`,
license `MIT`), then let it submit. It forks winget-pkgs under your GitHub account
and opens a pull request. Microsoft's automated validation runs on it and a moderator merges it,
usually within a few days. After that anyone can install with:

```powershell
winget install StephenMcCulloch.LogicLab
```

### Automatic updates

So that future releases update winget automatically:

1. Create a classic personal access token at <https://github.com/settings/tokens> with the `public_repo` scope.
2. Add it to this repository as an Actions secret named `WINGET_TOKEN`
   (**Settings > Secrets and variables > Actions > New repository secret**).

From then on, every final release tag also opens the winget update pull request for you.

## Code signing (optional)

The installer is not code signed, so Windows SmartScreen shows "Windows protected your PC" the first time it
runs (click **More info > Run anyway**). Signing with a certificate, for example via Azure Trusted Signing,
removes that warning.
