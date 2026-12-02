#define MyAppName "YouBex Player"
#define MyAppVersion "0.4.1"
#define MyAppPublisher "KyZer_HADOC"
#define MyAppExeName "YouBexPlayer.exe"

[Setup]
AppId={{BC780988-8EB0-4B3C-8A6E-1A0B02B65F8F}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\YouBex Player
DefaultGroupName=YouBex Player
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputDir=installer-output
OutputBaseFilename=YouBexPlayer-Setup-v0.4.1
SetupIconFile=icon.ico
UninstallDisplayIcon={app}\YouBexPlayer.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
Uninstallable=yes
ChangesAssociations=yes
VersionInfoVersion=0.4.1.0
VersionInfoCompany=KyZer_HADOC
VersionInfoDescription=YouBex Player Windows Installer
VersionInfoProductName=YouBex Player
VersionInfoProductVersion=0.4.1

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\YouBex Player"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\YouBex Player"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
; Register YouBex Player in Explorer's Open with application list for all supported audio formats.
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "YouBex Player"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\YouBexPlayer.exe"
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """""{app}\YouBexPlayer.exe"""" """"%1""""""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mp3"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".flac"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".wav"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".m4a"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".aac"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".ogg"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".opus"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".wma"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".aiff"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".aif"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".ape"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".mpc"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".alac"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\YouBexPlayer.exe\SupportedTypes"; ValueType: string; ValueName: ".wv"; ValueData: ""

; Adds a non-default MP3 context-menu action for the current Windows user.
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.mp3\shell\YouBexPlayer"; ValueType: string; ValueName: "MUIVerb"; ValueData: "Play with YouBex Player"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.mp3\shell\YouBexPlayer"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\YouBexPlayer.exe"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.mp3\shell\YouBexPlayer"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.mp3\shell\YouBexPlayer\command"; ValueType: string; ValueData: """{app}\YouBexPlayer.exe"" ""%1"""

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch YouBex Player"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent
