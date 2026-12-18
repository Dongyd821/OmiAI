#ifndef AppVersion
#define AppVersion "1.2.1"
#endif
#ifdef StandardEdition
#define LaunchArgs "--windows-voice"
#else
#define LaunchArgs "--reference-voice"
#endif
#define Root SourcePath + "..\"
[Setup]
AppId={{73F53537-2043-4C28-AB61-7AB17217C633}
AppName=Omi AI Robot
AppVersion={#AppVersion}
AppVerName=Omi AI Robot {#AppVersion}
AppPublisher=Omi Desktop Companion
DefaultDirName={localappdata}\Programs\OmiAI
DefaultGroupName=Omi AI Robot
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#Root}dist
OutputBaseFilename=OmiAI-Setup-{#AppVersion}-English-win-x64
SetupIconFile={#Root}assets\omi.ico
UninstallDisplayIcon={app}\DesktopPet.exe
Compression=lzma2/fast
SolidCompression=yes
LZMANumBlockThreads=4
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=yes
RestartApplications=no
AppMutex=Local\XiaoBanDesktopPet
SetupLogging=yes
#ifdef StandardEdition
InfoBeforeFile={#SourcePath}Setup-Info-Standard.txt
#else
InfoBeforeFile={#SourcePath}Setup-Info-English.txt
#endif
UninstallDisplayName=Omi AI Robot

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: checkedonce

[Files]
Source: "{#SourcePath}stage\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{userdesktop}\Omi AI Robot"; Filename: "{app}\DesktopPet.exe"; Parameters: "{#LaunchArgs}"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{group}\Omi AI Robot"; Filename: "{app}\DesktopPet.exe"; Parameters: "{#LaunchArgs}"; WorkingDir: "{app}"
Name: "{group}\User Guide"; Filename: "{app}\Docs\User-Guide-English.md"
Name: "{group}\Uninstall Omi AI Robot"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\DesktopPet.exe"; Parameters: "{#LaunchArgs}"; Description: "Launch Omi AI Robot"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\local-voice\generated"
Type: files; Name: "{app}\*-test.txt"

[Code]
function InitializeSetup(): Boolean;
var Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and (Release >= 528040);
  if not Result then MsgBox('Please install Microsoft .NET Framework 4.8 before running Omi Setup.', mbError, MB_OK);
end;
