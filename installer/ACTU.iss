; ACTU (AI Creation Tool for the User) -- Official Inno Setup Installer
; Compiles into a real professional Windows installer: dist\ACTU-Setup.exe

#define MyAppName "ACTU - AI Creation Tool for the User"
#define MyAppShort "ACTU"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "ACTU Open Source"
#define MyAppExeName "ACTU.exe"

[Setup]
AppId={{7B4E2D90-9F42-4D8E-A183-6C9F3A1120AC}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\ACTU
DefaultGroupName=ACTU
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=ACTU-Setup
SetupIconFile=..\assets\actu.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=force
RestartApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a Desktop shortcut"; GroupDescription: "Shortcuts & Pinning:"; Flags: checkedonce
Name: "taskbarpin"; Description: "Pin ACTU to Windows Taskbar"; GroupDescription: "Shortcuts & Pinning:"; Flags: checkedonce
Name: "startup"; Description: "Launch ACTU automatically when Windows starts"; GroupDescription: "Shortcuts & Pinning:"; Flags: unchecked
Name: "autodeps"; Description: "Auto-detect PC hardware & install missing AI engine / drivers (skips anything already installed)"; GroupDescription: "Universal Hardware Setup:"; Flags: checkedonce

[Files]
Source: "..\build\ACTU.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\actu.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "bootstrap_deps.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\ACTU (AI Creation Tool for the User)"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"
Name: "{group}\Uninstall ACTU"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ACTU"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"; Tasks: desktopicon
Name: "{userstartup}\ACTU"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"; Tasks: startup

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\bootstrap_deps.ps1"" -AppDir ""{app}"" -PinTaskbar 1"; StatusMsg: "Auto-detecting PC specs & verifying AI engine (skipping already installed)..."; Flags: runhidden waituntilterminated; Tasks: autodeps and taskbarpin
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\bootstrap_deps.ps1"" -AppDir ""{app}"" -PinTaskbar 0"; StatusMsg: "Auto-detecting PC specs & verifying AI engine (skipping already installed)..."; Flags: runhidden waituntilterminated; Tasks: autodeps and not taskbarpin
Filename: "{app}\{#MyAppExeName}"; Description: "Launch ACTU (AI Creation Tool for the User)"; Flags: nowait postinstall skipifsilent
