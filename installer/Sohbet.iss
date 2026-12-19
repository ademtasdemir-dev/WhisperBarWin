; Inno Setup 6 Script für Sohbet
; Erzeugt eine eigenständige, installierbare Windows-Setup-EXE inkl. .NET-Laufzeit und whisper.cpp (Vulkan + CPU)

#define MyAppName "Sohbet"
#ifndef MyAppVersion
  #define MyAppVersion "1.1.0"
#endif
#define MyAppPublisher "Sohbet Open Source"
#define MyAppURL "https://github.com/ademtasdemir-dev/WhisperBarWin"
#define MyAppExeName "Sohbet.exe"
#define PublishDir "..\publish\win-x64"

[Setup]
; Neue AppId seit v1.1.0 (Umbenennung WhisperBarWin -> Sohbet). Die alte AppId steht unten in LegacyAppId.
AppId={{3B7E5F21-9C4D-4E8A-B6F2-7A1D0C5E9B34}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=Output
OutputBaseFilename=Sohbet-Setup-{#MyAppVersion}
SetupIconFile=..\src\Sohbet\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName} (Lokales Offline-Diktat)
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
MinVersion=10.0.19041

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "Sohbet automatisch beim Start von Windows im Infobereich starten"; GroupDescription: "Windows-Integration:"; Flags: unchecked

[Files]
; Alle Dateien aus dem Self-Contained-Publish (ohne unnötige Linux/ARM/x86-Ordner)
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "runtimes\vulkan\linux-x64\*,runtimes\win-arm64\*,runtimes\win-x86\*,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "Lokales Offline-Diktat für Windows 11"
Name: "{group}\{#MyAppName} deinstallieren"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; Comment: "Lokales Offline-Diktat für Windows 11"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Sohbet"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{#MyAppName} jetzt starten"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\runtimes"

[Code]
const
  LegacyAppId = '{8D62E8C4-3F45-4A78-9A14-5B8E2C19A401}_is1';

function FindLegacyUninstaller(var UninstallString: String): Boolean;
var
  Key: String;
begin
  Key := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + LegacyAppId;
  Result := RegQueryStringValue(HKLM, Key, 'UninstallString', UninstallString)
    or RegQueryStringValue(HKCU, Key, 'UninstallString', UninstallString);
end;

// Entfernt eine vorhandene Installation unter dem alten Namen "WhisperBarWin".
// Einstellungen und Modelle bleiben erhalten und werden von Sohbet beim ersten Start übernommen.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  UninstallString: String;
  ResultCode: Integer;
begin
  Result := '';
  if FindLegacyUninstaller(UninstallString) then
  begin
    if WizardSilent() or (MsgBox('Es wurde eine ältere Version unter dem früheren Namen "WhisperBarWin" gefunden.' + #13#10#13#10 +
      'Soll sie jetzt entfernt werden? Deine Einstellungen und heruntergeladenen Sprachmodelle bleiben erhalten und werden von Sohbet automatisch übernommen.',
      mbConfirmation, MB_YESNO) = IDYES) then
    begin
      ShellExec('', RemoveQuotes(UninstallString), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent()) then
  begin
    DataDir := ExpandConstant('{localappdata}\Sohbet');
    if DirExists(DataDir) then
    begin
      if MsgBox('Möchtest du auch die lokal heruntergeladenen Whisper-Sprachmodelle und Einstellungen in "' + DataDir + '" entfernen?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
