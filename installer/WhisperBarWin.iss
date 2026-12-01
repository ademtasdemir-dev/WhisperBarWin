; Inno Setup 6 Script für WhisperBarWin
; Erzeugt eine eigenständige, installierbare Windows-Setup-EXE inkl. .NET-Laufzeit und whisper.cpp (Vulkan + CPU)

#define MyAppName "WhisperBarWin"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "WhisperBarWin Open Source"
#define MyAppURL "https://github.com/ademtasdemir-dev/WhisperBarWin"
#define MyAppExeName "WhisperBarWin.exe"
#define PublishDir "..\publish\win-x64"

[Setup]
AppId={{8D62E8C4-3F45-4A78-9A14-5B8E2C19A401}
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
OutputBaseFilename=WhisperBarWin-Setup-{#MyAppVersion}
SetupIconFile=..\src\WhisperBarWin\Assets\app.ico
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
Name: "autostart"; Description: "WhisperBarWin automatisch beim Start von Windows im Infobereich starten"; GroupDescription: "Windows-Integration:"; Flags: unchecked

[Files]
; Alle Dateien aus dem Self-Contained-Publish (ohne unnötige Linux/ARM/x86-Ordner)
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "runtimes\vulkan\linux-x64\*,runtimes\win-arm64\*,runtimes\win-x86\*,*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "Lokales Offline-Diktat für Windows 11"
Name: "{group}\{#MyAppName} deinstallieren"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; Comment: "Lokales Offline-Diktat für Windows 11"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WhisperBarWin"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{#MyAppName} jetzt starten"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\runtimes"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent()) then
  begin
    DataDir := ExpandConstant('{localappdata}\WhisperBarWin');
    if DirExists(DataDir) then
    begin
      if MsgBox('Möchtest du auch die lokal heruntergeladenen Whisper-Sprachmodelle und Einstellungen in "' + DataDir + '" entfernen?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
