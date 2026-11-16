# Releasing

1. Set `<Version>` in `Directory.Build.props` and add a section for it to `CHANGELOG.md`.
2. Commit, then tag and push:
   ```
   git tag v0.2.0
   git push origin main v0.2.0
   ```
3. The **Release** workflow tests, builds the self-contained app, the portable zip, the installer and `SHA256SUMS.txt`, then opens a **draft** GitHub release.
4. Check the draft and try the installer on a clean machine or a VM. Then publish the draft.

## Building locally

```
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1    # zip, setup exe and SHA256SUMS.txt in artifacts\
```

It needs Inno Setup 6 (`winget install JRSoftware.InnoSetup`). Before a release, refresh the
screenshots from a demo library (not your own):

```
powershell -ExecutionPolicy Bypass -File tools\screenshots.ps1 -Library <demo library>
```

## Code signing

Builds aren't signed yet. Without a signature, Windows SmartScreen shows "Windows protected your PC" the first time someone runs the installer, and they have to click **More info > Run anyway**. Signing removes that warning. Two options:

- **Azure Trusted Signing**: about $10 a month. It needs identity validation and plugs into GitHub Actions.
- **An OV or EV code-signing certificate** from a certificate authority: roughly $200–$400 a year.

Once you have a signing method, add a signing step to `release.yml` after "Build installer". Sign `dist\LaunchToaster.exe`, `dist\launchtoaster-organize.exe` and the setup exe.
