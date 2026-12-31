# Contributing

Thanks for your interest. LaunchToaster is a small hobby project, so the process is light.

- **Bugs and ideas:** open an issue. For a bug, the version, your Windows version and the steps
  help most. `%APPDATA%\LaunchToaster\diagnostics.log` often explains a problem; look it over
  before attaching it, since it names apps and folders on your PC.
- **Pull requests:** welcome for fixes. For anything larger, open an issue first so we can agree on
  the approach. Keep changes focused, and add a test in `tests/LaunchToaster.Tests` for anything
  in `LaunchToaster.Core`.
- **Spelling:** American English in code, UI text and docs (color, organize, favorite).
- **UI changes:** `LaunchToaster.exe --render out.png …` draws the shelf or a window without opening
  it. Attach a before and after picture. See the
  [configuration reference](docs/CONFIGURATION.md#command-line) for its options.

## Building

You need Windows and the .NET 10 SDK.

```
dotnet build
dotnet test
```

See the [README](README.md#building-from-source) for publishing and the installer. By contributing,
you agree your contribution is released under the project's [MIT License](LICENSE).
