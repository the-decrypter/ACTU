; ACTU (AI Creation Tool for the User) v6.1.1 -- Official Inno Setup Installer
; Upgrades the installed ACTU files in place.

#define MyAppName "ACTU - AI Creation Tool for the User"
#define MyAppVersion "6.1.1"
#define MyAppPublisher "the-decrypter / ACTU"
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
UninstallLogMode=new
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
CloseApplicationsFilter=ACTU.exe
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a Desktop shortcut"; GroupDescription: "Shortcuts and Pinning:"; Flags: checkedonce
Name: "taskbarpin"; Description: "Pin ACTU to Windows Taskbar"; GroupDescription: "Shortcuts and Pinning:"; Flags: checkedonce
Name: "startup"; Description: "Launch ACTU automatically when Windows starts"; GroupDescription: "Shortcuts and Pinning:"; Flags: unchecked
Name: "autodeps"; Description: "Auto-detect PC hardware and verify local AI engine (skips anything already installed)"; GroupDescription: "Universal Hardware Setup:"; Flags: checkedonce

Name: "nativeprofile"; Description: "Start in ACTU Native training mode"; GroupDescription: "Training preferences:"; Flags: unchecked

[Dirs]
Name: "{app}\knowledge"

[Files]
Source: "..\build\ACTU.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\actu.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\trainer\train_student.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\requirements.txt"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\scratch_model.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\native_runtime.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\infer_scratch.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\bench_tensor.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\mach_scraper.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\fts_query.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\bulk_curriculum.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\public_curriculum.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\research_starter.jsonl"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\batch_verify.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "bootstrap_deps.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\ACTU (AI Creation Tool for the User)"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"
Name: "{group}\Uninstall ACTU"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ACTU"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"; Tasks: desktopicon
Name: "{userstartup}\ACTU"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"; Tasks: startup

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\bootstrap_deps.ps1"" -AppDir ""{app}"" -PinTaskbar 1"; StatusMsg: "Verifying hardware and local AI engine (skipping already installed)..."; Flags: runhidden waituntilterminated; Tasks: autodeps and taskbarpin
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\bootstrap_deps.ps1"" -AppDir ""{app}"" -PinTaskbar 0"; StatusMsg: "Verifying hardware and local AI engine (skipping already installed)..."; Flags: runhidden waituntilterminated; Tasks: autodeps and not taskbarpin
Filename: "{app}\{#MyAppExeName}"; Description: "Launch ACTU v6.1.1"; Flags: nowait postinstall skipifsilent


[Code]
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and not WizardSilent then
  begin
    if WizardIsTaskSelected('nativeprofile') then
      SaveStringToFile(ExpandConstant('{app}\setup_profile.txt'), 'native', False)
    else
      SaveStringToFile(ExpandConstant('{app}\setup_profile.txt'), 'standard', False);
  end;
end;
