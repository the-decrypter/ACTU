; ACTU (AI Creation Tool for the User) v5.4.0 -- Official Inno Setup Installer
; Automatically uninstalls ALL older ACTU & AI Forge Studio versions cleanly before installing!

#define MyAppName "ACTU - AI Creation Tool for the User"
#define MyAppVersion "5.4.0"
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
CloseApplications=force
RestartApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a Desktop shortcut"; GroupDescription: "Shortcuts and Pinning:"; Flags: checkedonce
Name: "taskbarpin"; Description: "Pin ACTU to Windows Taskbar"; GroupDescription: "Shortcuts and Pinning:"; Flags: checkedonce
Name: "startup"; Description: "Launch ACTU automatically when Windows starts"; GroupDescription: "Shortcuts and Pinning:"; Flags: unchecked
Name: "autodeps"; Description: "Auto-detect PC hardware and verify local AI engine (skips anything already installed)"; GroupDescription: "Universal Hardware Setup:"; Flags: checkedonce

[InstallDelete]
Type: files; Name: "{app}\ui.html"
Type: files; Name: "{app}\Microsoft.Web.WebView2.Core.dll"
Type: files; Name: "{app}\Microsoft.Web.WebView2.WinForms.dll"
Type: files; Name: "{app}\WebView2Loader.dll"
Type: filesandordirs; Name: "{app}\runtimes"

[Dirs]
Name: "{app}\knowledge"

[Files]
Source: "..\build\ACTU.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\actu.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\trainer\train_student.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\infer_scratch.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\bench_tensor.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\mach_scraper.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
Source: "..\trainer\fts_query.py"; DestDir: "{app}\trainer"; Flags: ignoreversion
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
Filename: "{app}\{#MyAppExeName}"; Description: "Launch ACTU v5.4.0"; Flags: nowait postinstall skipifsilent

[Code]
procedure KillRunningLegacyProcesses();
var
  RC: Integer;
begin
  Exec('taskkill.exe', '/F /IM ACTU.exe', '', SW_HIDE, ewWaitUntilTerminated, RC);
  Exec('taskkill.exe', '/F /IM AI-Forge-Studio.exe', '', SW_HIDE, ewWaitUntilTerminated, RC);
  Exec('taskkill.exe', '/F /IM llama-server.exe', '', SW_HIDE, ewWaitUntilTerminated, RC);
end;

procedure WaitForInnoUninstallerClone();
var
  RC, Tries: Integer;
begin
  for Tries := 1 to 40 do
  begin
    Exec('powershell.exe',
      '-NoProfile -Command "if (Get-Process | Where-Object { $_.ProcessName -like ''_iu*'' }) { exit 1 } else { exit 0 }"',
      '', SW_HIDE, ewWaitUntilTerminated, RC);
    if RC = 0 then Break;
    Sleep(250);
  end;
end;

procedure UninstallKeyIfPresent(RootKey: Integer; RegPath: String);
var
  UninstStr: String;
  RC: Integer;
begin
  if RegQueryStringValue(RootKey, RegPath, 'UninstallString', UninstStr) then
  begin
    UninstStr := RemoveQuotes(UninstStr);
    if (UninstStr <> '') and FileExists(UninstStr) then
    begin
      Exec(UninstStr, '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES', '', SW_HIDE, ewWaitUntilTerminated, RC);
      WaitForInnoUninstallerClone();
      Sleep(400);
    end;
  end;
end;

procedure RemoveLegacyAIForgeStudio();
var
  OldDir, Desk, StartM, StartupM: String;
begin
  OldDir := ExpandConstant('{localappdata}\Programs\AI-Forge-Studio');
  if DirExists(OldDir) then DelTree(OldDir, True, True, True);

  Desk := ExpandConstant('{userdesktop}\AI Forge Studio.lnk');
  if FileExists(Desk) then DeleteFile(Desk);
  StartM := ExpandConstant('{userprograms}\AI Forge Studio.lnk');
  if FileExists(StartM) then DeleteFile(StartM);
  StartupM := ExpandConstant('{userstartup}\AI Forge Studio.lnk');
  if FileExists(StartupM) then DeleteFile(StartupM);

  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\AIForgeStudio');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  KillRunningLegacyProcesses();
  UninstallKeyIfPresent(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{7B4E2D90-9F42-4D8E-A183-6C9F3A1120AC}_is1');
  UninstallKeyIfPresent(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{7B4E2D90-9F42-4D8E-A183-6C9F3A1120AC}_is1');
  RemoveLegacyAIForgeStudio();
end;
