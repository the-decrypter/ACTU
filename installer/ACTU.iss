; LMT (Local Model Trainer) v7.1.1 -- Official Inno Setup Installer
; Upgrades the installed ACTU files in place.

#define MyAppName "LMT - Local Model Trainer"
#define MyAppVersion "7.1.1"
#define MyAppPublisher "the-decrypter"
#define MyAppExeName "LMT.exe"

[Setup]
AppId={{7B4E2D90-9F42-4D8E-A183-6C9F3A1120AC}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\ACTU
DefaultGroupName=LMT
VersionInfoVersion=7.1.1.0
VersionInfoProductName=Local Model Trainer
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=LMT-Setup-7.1.1
SetupIconFile=..\build\actu.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallLogMode=new
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
CloseApplicationsFilter=LMT.exe,ACTU.exe
RestartApplications=no
ChangesAssociations=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a Desktop shortcut"; GroupDescription: "Shortcuts and Pinning:"; Flags: checkedonce
Name: "taskbarpin"; Description: "Pin LMT to Windows Taskbar"; GroupDescription: "Shortcuts and Pinning:"; Flags: checkedonce
Name: "startup"; Description: "Launch LMT automatically when Windows starts"; GroupDescription: "Shortcuts and Pinning:"; Flags: unchecked
Name: "autodeps"; Description: "Auto-detect PC hardware and verify local AI engine (skips anything already installed)"; GroupDescription: "Universal Hardware Setup:"; Flags: checkedonce

Name: "basic"; Description: "Basic - guided fine-tuning"; GroupDescription: "Workspace:"; Flags: exclusive
Name: "advanced"; Description: "Advanced - custom training and beta tools"; GroupDescription: "Workspace:"; Flags: exclusive unchecked
Name: "automatic"; Description: "Auto-detect memory and GPU"; GroupDescription: "Computer:"; Flags: exclusive
Name: "lowmemory"; Description: "Low memory"; GroupDescription: "Computer:"; Flags: exclusive unchecked
Name: "performance"; Description: "Performance"; GroupDescription: "Computer:"; Flags: exclusive unchecked
Name: "nativeprofile"; Description: "Default to LMT checkpoints in Advanced (Beta, CPU or NVIDIA)"; GroupDescription: "Training preferences:"; Flags: unchecked

[Dirs]
Name: "{app}\knowledge"

[Files]
Source: "..\build\LMT.exe"; DestDir: "{app}"; DestName: "ACTU.exe"; Flags: onlyifdestfileexists ignoreversion
Source: "..\permission-url.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "..\trainer\export_lmt.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\stack_v2_miner.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\build\LMT.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\build\actu.ico"; DestDir: "{app}"; Flags: ignoreversion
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

[UninstallDelete]
Type: files; Name: "{app}\actu-install.marker"

[Registry]
Root: HKCU; Subkey: "Software\Classes\.lmt"; ValueType: string; ValueData: "ACTU.NativeModel"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\.actufile"; ValueType: string; ValueData: "ACTU.KnowledgeInventory"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\ACTU.KnowledgeInventory"; ValueType: string; ValueData: "LMT Knowledge Inventory"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\ACTU.KnowledgeInventory\DefaultIcon"; ValueType: string; ValueData: "{app}\actu.ico"
Root: HKCU; Subkey: "Software\Classes\ACTU.KnowledgeInventory\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" --open ""%1"""
Root: HKCU; Subkey: "Software\Classes\.actumodel"; ValueType: string; ValueData: "ACTU.NativeModel"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\ACTU.NativeModel"; ValueType: string; ValueData: "LMT Model"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\ACTU.NativeModel\DefaultIcon"; ValueType: string; ValueData: "{app}\actu.ico"
Root: HKCU; Subkey: "Software\Classes\ACTU.NativeModel\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" --open ""%1"""

[Icons]
Name: "{group}\LMT (Local Model Trainer)"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"
Name: "{group}\Uninstall LMT"; Filename: "{uninstallexe}"
Name: "{autodesktop}\LMT"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"; Tasks: desktopicon
Name: "{userstartup}\ACTU"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\actu.ico"; Tasks: startup

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\bootstrap_deps.ps1"" -AppDir ""{app}"" -PinTaskbar 1"; StatusMsg: "Verifying hardware and local AI engine (skipping already installed)..."; Flags: runhidden waituntilterminated; Tasks: autodeps and taskbarpin
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\bootstrap_deps.ps1"" -AppDir ""{app}"" -PinTaskbar 0"; StatusMsg: "Verifying hardware and local AI engine (skipping already installed)..."; Flags: runhidden waituntilterminated; Tasks: autodeps and not taskbarpin
Filename: "{app}\{#MyAppExeName}"; Description: "Launch LMT v7.1.1"; Flags: nowait postinstall skipifsilent


[Code]
var
  KnowledgePage: TInputOptionWizardPage;

procedure InitializeWizard;
begin
  KnowledgePage := CreateInputOptionPage(wpSelectTasks, 'Knowledge storage',
    'Choose whether to keep your existing ACTU knowledge.',
    'Setup will keep your existing knowledge unless you choose to delete it here.', False, False);
  KnowledgePage.Add('Delete all existing ACTU knowledge and start with an empty folder');
  KnowledgePage.Values[0] := False;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = KnowledgePage.ID) and KnowledgePage.Values[0] then
    Result := MsgBox('Permanently delete the ACTU knowledge folders, including scraped pages, public datasets, and verification queues? Models and chats are stored separately.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResetExitCode: Integer;
begin
  if CurStep = ssPostInstall then
    SaveStringToFile(ExpandConstant('{app}\actu-install.marker'), '{#MyAppVersion}', False);
  if (CurStep = ssPostInstall) and not WizardSilent and KnowledgePage.Values[0] then
  begin
    if not Exec(ExpandConstant('{app}\{#MyAppExeName}'), '--reset-knowledge', ExpandConstant('{app}'),
      SW_HIDE, ewWaitUntilTerminated, ResetExitCode) or (ResetExitCode <> 0) then
      MsgBox('ACTU could not finish clearing the knowledge folders. Close ACTU and check crash.log in your local ACTU app data folder before retrying.', mbError, MB_OK)
    else
      ForceDirectories(ExpandConstant('{app}\knowledge\sorted-knowledge'));
  end;
  if (CurStep = ssPostInstall) and not WizardSilent then
  begin
    SaveStringToFile(ExpandConstant('{app}\workspace.txt'),
      IntToStr(Ord(WizardIsTaskSelected('advanced'))) +
      IntToStr(Ord(WizardIsTaskSelected('lowmemory')) + 2 * Ord(WizardIsTaskSelected('performance'))),False);
    if WizardIsTaskSelected('nativeprofile') then
      SaveStringToFile(ExpandConstant('{app}\setup_profile.txt'), 'native', False)
    else
      SaveStringToFile(ExpandConstant('{app}\setup_profile.txt'), 'standard', False);
  end;
end;
