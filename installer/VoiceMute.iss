; Built by scripts/publish.ps1, which passes AppVersion, Arch, SourceDir and OutputDir.
; Another name gives a test installation that is independent of a real one.
#ifndef Name
  #define Name "VoiceMute"
#endif
#if Arch == "arm64"
  #define Allowed "arm64"
#else
  #define Allowed "x64compatible"
#endif

[Setup]
#if Name == "VoiceMute"
AppId={{7C1B5D2E-52B4-4E0E-9A0C-3C8C5B6B1A47}
#else
AppId={#Name}
#endif
AppName={#Name}
AppVersion={#AppVersion}
AppPublisher=VoiceMute
DefaultDirName={autopf}\{#Name}
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed={#Allowed}
ArchitecturesInstallIn64BitMode={#Allowed}
MinVersion=10.0.19045
OutputDir={#OutputDir}
OutputBaseFilename={#Name}-{#AppVersion}-{#Arch}-setup
SetupIconFile=..\src\VoiceMute.App\VoiceMute.ico
UninstallDisplayIcon={app}\VoiceMute.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; The running application is asked to exit in PrepareToInstall, so that it restores audio itself.
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"

[CustomMessages]
en.StillRunning=VoiceMute is still running. Exit it from the notification area and try again.
pl.StillRunning=VoiceMute nadal działa. Zakończ program z zasobnika systemowego i spróbuj ponownie.
en.RemoveData=Do you also want to remove VoiceMute settings and logs?
pl.RemoveData=Czy usunąć także ustawienia i logi VoiceMute?

[InstallDelete]
; Files of an older runtime must not mix with the new one.
; Only in a folder that really holds VoiceMute, because /DIR can name any folder.
Type: files; Name: "{app}\*.dll"; Check: HoldsVoiceMute

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\VoiceMute.exe"

[Registry]
; The application creates this value according to its settings; the uninstaller removes it.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#Name}"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\VoiceMute.exe"; Parameters: "--settings"; Description: "{cm:LaunchProgram,VoiceMute}"; Flags: nowait postinstall skipifsilent

[Code]
function HoldsVoiceMute(): Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\VoiceMute.exe')) and FileExists(ExpandConstant('{app}\VoiceMute.Core.dll'));
end;

function StopApplication(): Boolean;
var
  ExitCode: Integer;
  Path: String;
begin
  Path := ExpandConstant('{app}\VoiceMute.exe');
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
      DelTree(ExpandConstant('{localappdata}\VoiceMute'), True, True, True);
end;
