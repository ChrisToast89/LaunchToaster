# Third-party notices

LaunchToaster is released under the [MIT License](LICENSE). It is built on, and its release
downloads include, software from the projects below. Each keeps its own copyright and license.

## Included in the download

The installer and the portable zip are *self-contained*: they carry a private copy of the .NET
runtime so you don't need to install .NET. That copy includes:

| Component | Copyright | License |
|---|---|---|
| .NET runtime and base class libraries ([dotnet/runtime](https://github.com/dotnet/runtime)) | .NET Foundation and Contributors | MIT |
| Windows Presentation Foundation, WPF ([dotnet/wpf](https://github.com/dotnet/wpf)) | .NET Foundation and Contributors | MIT |
| Windows Forms ([dotnet/winforms](https://github.com/dotnet/winforms)), used for the tray icon and its menu | .NET Foundation and Contributors | MIT |
| Microsoft.VisualBasic (part of dotnet/runtime), used to send files to the Recycle Bin | .NET Foundation and Contributors | MIT |

The .NET license text:

```
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

The .NET runtime itself contains code from other open-source projects. Their notices are listed in
each repository's `THIRD-PARTY-NOTICES.TXT`:
[runtime](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT),
[wpf](https://github.com/dotnet/wpf/blob/main/THIRD-PARTY-NOTICES.TXT),
[winforms](https://github.com/dotnet/winforms/blob/main/THIRD-PARTY-NOTICES.TXT).

## Used to build, not included

| Tool | Use | License |
|---|---|---|
| [Inno Setup](https://jrsoftware.org/isinfo.php) by Jordan Russell and Martijn Laan | Builds `LaunchToaster-<version>-setup.exe` | [Inno Setup License](https://jrsoftware.org/files/is/license.txt): free for non-commercial use, which covers this free, open-source project. A commercial release would need an Inno Setup commercial license |
| [xUnit.net](https://xunit.net/), [Microsoft.NET.Test.Sdk](https://github.com/microsoft/vstest), [coverlet](https://github.com/coverlet-coverage/coverlet) | Automated tests | Apache 2.0 / MIT / MIT |

## Provided by Windows, not included

LaunchToaster draws on things already on your PC and doesn't redistribute them:

- **Segoe Fluent Icons** (or Segoe MDL2 Assets on Windows 10): the symbols on group tiles and buttons. These fonts belong to Microsoft and ship with Windows.
- **App, file and folder icons**: read from the apps and files themselves through the Windows shell. They belong to their respective owners.
- **Windows' own icon libraries** (`imageres.dll`, `shell32.dll`, `ddores.dll`, `mmres.dll`): offered in the app icon picker so you can choose from them on your own PC.

## Icon packs

LaunchToaster contains no icon packs. Packs you add are your own files, under their authors' terms;
many are licensed for personal use only.

## Trademarks

Windows is a trademark of the Microsoft group of companies. Stardock and IconPackager are trademarks
of Stardock Corporation. LaunchToaster is an independent project. It is not affiliated with or
endorsed by Microsoft or Stardock. Other product names and logos shown in screenshots belong to their
owners and appear only as examples of apps on a shelf.
