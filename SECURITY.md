# Security

## Reporting a problem

Please don't open a public issue for a security problem. Report it privately through
**Security > Report a vulnerability** on this repository's GitHub page. Include the LaunchToaster
version (⋯ > Settings shows it), your Windows version, and steps to reproduce.

This is a hobby project maintained in spare time, so there's no guaranteed response time, but
reports are read and fixed problems are noted in the [changelog](CHANGELOG.md).

## Supported versions

Only the latest release gets fixes.

## What LaunchToaster does and doesn't do

- It makes **no network connections** and collects nothing.
- It runs as your user and never asks for admin rights. The setup installs per-user.
- It launches only what you put on the shelf, the same way double-clicking a shortcut in File
  Explorer does.
- Its settings, launch history and logs stay in `%APPDATA%\LaunchToaster`.
- The downloads aren't code-signed. Check them against `SHA256SUMS.txt` on the release page, or
  build from source.
