; Makes Figure-Eight-Setup.exe with Inno Setup:  ISCC /DVersion=1.4 /DApp=<folder with the finished app> /O<where to> setup.iss
[Setup]
AppId={{6B0E2F0C-6C7A-4B52-9B0B-2F8E1C5D8A26}
AppName=Figure Eight
AppVersion={#Version}
AppVerName=Figure Eight {#Version}
AppPublisher=Figure Eight, a fan-made game
AppPublisherURL=https://github.com/kei246la/figure-eight
VersionInfoVersion={#Version}
DefaultDirName={localappdata}\Programs\Figure Eight
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
AppMutex=FigureEight
CloseApplications=no
OutputBaseFilename=Figure-Eight-Setup
SetupIconFile=icon.ico
UninstallDisplayIcon={app}\Figure Eight.exe
UninstallDisplayName=Figure Eight
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes

[Tasks]
Name: desktop; Description: "Put Figure Eight on the desktop"

[InstallDelete]
Type: filesandordirs; Name: "{app}\game"

[Files]
Source: "{#App}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Figure Eight"; Filename: "{app}\Figure Eight.exe"
Name: "{autodesktop}\Figure Eight"; Filename: "{app}\Figure Eight.exe"; Tasks: desktop

[Run]
Filename: "{app}\Figure Eight.exe"; Description: "Start Figure Eight"; Flags: nowait postinstall skipifsilent

; Saves are in %APPDATA%\Figure Eight and stay when the game is removed. Only what the app made for itself goes.
[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Figure Eight"
