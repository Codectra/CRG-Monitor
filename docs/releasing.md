# Releasing a new version

For the author. Signing updates needs PowerShell 7.

1. Before the very first release, run `installer\new-update-key.ps1` in PowerShell 7. It creates the private key for signing updates and writes its public half into `UpdateKey.cs`. Back up the file with the key and its password. Without them no installed copy can ever be updated again.
2. Change the version in `Directory.Build.props` and merge it.
3. Run `.\build.ps1`, which creates the installer and the portable version, and then `installer\sign-update.ps1`, which asks for the password once, signs both and creates `artifacts\update.txt`.
4. Create a release with the tag `v` and the version, for example `v1.1.0`, and add these files from `artifacts` to it: `CrgMonitorSetup.exe`, `CrgMonitorPortable.zip`, `portable\CrgMonitorPortable.exe` and `update.txt`. People download the .zip, portable copies update themselves from the .exe. All of them have to come from the same build, otherwise the checksums do not match.
5. For winget, run `installer\winget-manifest.ps1`, which describes the release in `artifacts\winget`, and after the release is public `installer\winget-submit.ps1`. It checks that the installer in the release is the described one and opens a pull request at [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) from the account that `gh` is signed in to. The first time a bot asks you to agree to the Contributor License Agreement of Microsoft there. Every version needs its own pull request.
