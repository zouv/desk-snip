; DeskSnip per-user installer (Inno Setup 6).
; Build with: ISCC.exe /DMyVersion=<x.y.z> /DSourceDir=<unpack dir> /DOutputDir=<release dir> installer\DeskSnip.iss

#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\release\unpack"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist\release"
#endif

[Setup]
AppId={{51C6CE61-F9C7-4ABA-8BFC-A3880B3C72C9}
AppName=DeskSnip
AppVersion={#MyVersion}
AppVerName=DeskSnip {#MyVersion}
AppPublisher=DeskSnip
DefaultDirName={localappdata}\Programs\DeskSnip
DefaultGroupName=DeskSnip
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=DeskSnip_{#MyVersion}_win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\DeskSnip.exe
SetupIconFile=..\src\DeskSnip.App\Assets\DeskSnip.ico
VersionInfoVersion={#MyVersion}.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加任务："; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\DeskSnip"; Filename: "{app}\DeskSnip.exe"
Name: "{group}\卸载 DeskSnip"; Filename: "{uninstallexe}"
Name: "{userdesktop}\DeskSnip"; Filename: "{app}\DeskSnip.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\DeskSnip.exe"; Description: "启动 DeskSnip"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; User data lives in %LOCALAPPDATA%\DeskSnip and is intentionally kept.
