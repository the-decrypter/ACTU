@echo off
setlocal EnableDelayedExpansion
title ACTU v1.1.0 - Build Native EXE and Inno Setup Installer
cd /d "%~dp0"

if not exist "%~dp0src\Program.cs" (
    echo [ERROR] Please extract ACTU-v1.1.0-Update-Kit.zip first!
    pause
    exit /b 1
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -Path '%~dp0' -Recurse | Unblock-File -ErrorAction SilentlyContinue"

if not exist "build" mkdir build
if not exist "dist" mkdir dist

echo [1/3] Compiling pure native Windows ACTU.exe v1.1.0...
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319"

"!CSC!" /nologo /optimize /platform:x64 /target:winexe /out:"build\ACTU.exe" ^
    /win32icon:"assets\actu.ico" ^
    /reference:"!FX!\System.dll" ^
    /reference:"!FX!\System.Core.dll" ^
    /reference:"!FX!\System.Drawing.dll" ^
    /reference:"!FX!\System.Windows.Forms.dll" ^
    /reference:"!FX!\System.Web.Extensions.dll" ^
    "src\Theme.cs" "src\HardwareEngine.cs" "src\LlamaEngine.cs" "src\ToolsAndMemory.cs" "src\ForgeEngine.cs" "src\GpuUnlockEngine.cs" "src\AutoUpdater.cs" "src\MainForm.cs" "src\Program.cs"

if !errorlevel! neq 0 (
    echo [ERROR] ACTU.exe compilation failed! See lines above.
    pause
    exit /b 1
)
echo [OK] Compiled build\ACTU.exe

echo [2/3] Checking Inno Setup Compiler (skipping if installed)...
set "ISCC="
if exist "C:\Program Files\Inno Setup 7\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 7\ISCC.exe"
if not defined ISCC if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe"
if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"

if not defined ISCC (
    echo Installing Inno Setup 7 via winget...
    winget install --id JRSoftware.InnoSetup.7 -e --accept-package-agreements --accept-source-agreements --silent
    if exist "C:\Program Files\Inno Setup 7\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 7\ISCC.exe"
    if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe"
)

if defined ISCC (
    echo [3/3] Compiling dist\ACTU-Setup.exe ...
    "!ISCC!" "installer\ACTU.iss"
    if !errorlevel! equ 0 if exist "dist\ACTU-Setup.exe" (
        echo [OK] Launching dist\ACTU-Setup.exe ...
        start "" "dist\ACTU-Setup.exe"
        exit /b 0
    )
)

echo [INFO] Installing ACTU.exe directly to %LOCALAPPDATA%\Programs\ACTU ...
set "INSTDIR=%LOCALAPPDATA%\Programs\ACTU"
if not exist "!INSTDIR!\trainer" mkdir "!INSTDIR!\trainer"
copy /y "build\ACTU.exe" "!INSTDIR!\ACTU.exe" >nul
copy /y "assets\actu.ico" "!INSTDIR!\actu.ico" >nul
copy /y "trainer\train_student.py" "!INSTDIR!\trainer\train_student.py" >nul
copy /y "trainer\infer_scratch.py" "!INSTDIR!\trainer\infer_scratch.py" >nul
copy /y "installer\bootstrap_deps.ps1" "!INSTDIR!\bootstrap_deps.ps1" >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "!INSTDIR!\bootstrap_deps.ps1" -AppDir "!INSTDIR!" -PinTaskbar 1
start "" "!INSTDIR!\ACTU.exe"
pause
