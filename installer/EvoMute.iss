; Built by scripts/publish.ps1, which passes AppVersion, Arch, SourceDir and OutputDir.
; Another name gives a test installation that is independent of a real one.
#ifndef Name
  #define Name "EvoMute"
#endif
#if Arch == "arm64"
  #define Allowed "arm64"
#else
  #define Allowed "x64compatible"
#endif

[Setup]
#if Name == "EvoMute"
AppId={{E5A4F0C2-9D7B-4B8E-A1F3-6C2D8E90B7A4}
#else
AppId={#Name}
#endif
AppName={#Name}
AppVersion={#AppVersion}
AppPublisher=EvoMute
DefaultDirName={autopf}\{#Name}
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed={#Allowed}
ArchitecturesInstallIn64BitMode={#Allowed}
MinVersion=10.0.19045
OutputDir={#OutputDir}
OutputBaseFilename={#Name}-{#AppVersion}-{#Arch}-setup
SetupIconFile=..\src\EvoMute.App\EvoMute.ico
UninstallDisplayIcon={app}\EvoMute.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; The running application is asked to exit in PrepareToInstall, so that it restores audio itself.
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"

[CustomMessages]
en.StillRunning=EvoMute is still running. Exit it from the notification area and try again.
pl.StillRunning=EvoMute nadal działa. Zakończ program z zasobnika systemowego i spróbuj ponownie.
en.RemoveData=Do you also want to remove EvoMute settings and logs?
pl.RemoveData=Czy usunąć także ustawienia i logi EvoMute?

[InstallDelete]
; Files of an older runtime must not mix with the new one.
; Only in a folder that really holds EvoMute, because /DIR can name any folder.
Type: files; Name: "{app}\*.dll"; Check: HoldsEvoMute

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\EvoMute.exe"

[Registry]
; The application creates this value according to its settings; the uninstaller removes it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#Name}"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\EvoMute.exe"; Parameters: "--settings"; Description: "{cm:LaunchProgram,EvoMute}"; Flags: nowait postinstall skipifsilent

[Code]
function HoldsEvoMute(): Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\EvoMute.exe')) and FileExists(ExpandConstant('{app}\EvoMute.Core.dll'));
end;

function StopApplication(): Boolean;
var
  ExitCode: Integer;
  Path: String;
begin
  Path := ExpandConstant('{app}\EvoMute.exe');
  Result := not FileExists(Path);
  if not Result then
    Result := Exec(Path, '--exit', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) and (ExitCode = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if not StopApplication() then
    Result := CustomMessage('StillRunning');
end;

function InitializeUninstall(): Boolean;
begin
  Result := StopApplication();
  if not Result then
    SuppressibleMsgBox(CustomMessage('StillRunning'), mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent() then
    if MsgBox(CustomMessage('RemoveData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{localappdata}\EvoMute'), True, True, True);
end;
