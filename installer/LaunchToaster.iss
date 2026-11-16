; Inno Setup script for LaunchToaster. Build after tools\publish.ps1 (or just run tools\build-installer.ps1):
;   iscc /DAppVersion=0.7.0 installer\LaunchToaster.iss
; Output: artifacts\LaunchToaster-<version>-setup.exe
;
; Per-user install (no admin prompt), by default into %LOCALAPPDATA%\Programs\LaunchToaster.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{8C1E4F6B-3D2A-4E7B-9F51-ED5E1F0A2C77}
AppName=LaunchToaster
AppVersion={#AppVersion}
AppVerName=LaunchToaster {#AppVersion}
AppPublisher=LaunchToaster contributors
AppCopyright=Copyright (c) 2026 LaunchToaster contributors. MIT License.
VersionInfoVersion={#AppVersion}
VersionInfoDescription=LaunchToaster setup
DefaultDirName={localappdata}\Programs\LaunchToaster
DisableProgramGroupPage=yes
DisableDirPage=auto
DisableReadyPage=yes
PrivilegesRequired=lowest
OutputDir=..\artifacts
OutputBaseFilename=LaunchToaster-{#AppVersion}-setup
SetupIconFile=..\src\LaunchToaster\Assets\shelf.ico
UninstallDisplayIcon={app}\LaunchToaster.exe
UninstallDisplayName=LaunchToaster
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=yes
CloseApplicationsFilter=LaunchToaster.exe,launchtoaster-organize.exe

[Tasks]
Name: "startup"; Description: "Start LaunchToaster when I sign in to Windows"; GroupDescription: "Options:"

[Files]
Source: "..\dist\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\LaunchToaster"; Filename: "{app}\LaunchToaster.exe"; Comment: "A vertical app launcher on the edge of your screen"

[Registry]
; Same value the app's own "Start with Windows" setting uses, so either can turn it off.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LaunchToaster"; \
    ValueData: """{app}\LaunchToaster.exe"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\LaunchToaster.exe"; Description: "Start LaunchToaster now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Ask a running shelf to exit cleanly (so it gives its reserved screen strip back) and wait for it.
Filename: "{app}\LaunchToaster.exe"; Parameters: "--exit"; Flags: runhidden waituntilterminated; RunOnceId: "StopLaunchToaster"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  { Upgrading: ask the running shelf to exit cleanly first, so it gives back its screen strip. }
  if FileExists(ExpandConstant('{app}\LaunchToaster.exe')) then
    Exec(ExpandConstant('{app}\LaunchToaster.exe'), '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    { The library (your shortcuts) is never touched. Settings are removed only if asked; a silent
      uninstall (/SILENT, /VERYSILENT with /SUPPRESSMSGBOXES) never asks and keeps them. }
    if SuppressibleMsgBox('Also remove LaunchToaster''s settings and launch history?' + #13#10 +
              'Your library folder of shortcuts is kept either way.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(ExpandConstant('{userappdata}\LaunchToaster'), True, True, True);
  end;
end;
