@echo off
setlocal EnableDelayedExpansion
title ACTU v4.0.1 - Build Native WPF App and Auto-Upgrading Inno Setup Installer
cd /d "%~dp0"

if not exist "%~dp0src\Program.cs" (
    echo [ERROR] Please extract ACTU-v4.0.1-Ultimate-Kit.zip first!
    pause
    exit /b 1
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -Path '%~dp0' -Recurse | Unblock-File -ErrorAction SilentlyContinue"

echo [1/3] Compiling 100%% Native DirectX WPF ACTU.exe v4.0.1 (14 Modules, Zero HTML)...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\compile_actu.ps1"
if !errorlevel! neq 0 (
    echo [ERROR] Compilation failed! See compiler messages above.
    pause
    exit /b 1
)

echo [2/3] Checking Inno Setup Compiler (skipping if already installed)...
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
    echo [3/3] Compiling professional Windows installer: dist\ACTU-Setup.exe ...
    "!ISCC!" "installer\ACTU.iss"
    if !errorlevel! equ 0 if exist "dist\ACTU-Setup.exe" (
        echo [OK] Launching dist\ACTU-Setup.exe (will automatically uninstall older versions)...
        start "" "dist\ACTU-Setup.exe"
        exit /b 0
    )
)

echo [INFO] Installing ACTU.exe directly to %LOCALAPPDATA%\Programs\ACTU ...
set "INSTDIR=%LOCALAPPDATA%\Programs\ACTU"
if not exist "!INSTDIR!\trainer" mkdir "!INSTDIR!\trainer"
if not exist "!INSTDIR!\knowledge" mkdir "!INSTDIR!\knowledge"
copy /y "build\ACTU.exe" "!INSTDIR!\ACTU.exe" >nul
copy /y "assets\actu.ico" "!INSTDIR!\actu.ico" >nul
copy /y "trainer\train_student.py" "!INSTDIR!\trainer\train_student.py" >nul
copy /y "trainer\infer_scratch.py" "!INSTDIR!\trainer\infer_scratch.py" >nul
copy /y "trainer\bench_tensor.py" "!INSTDIR!\trainer\bench_tensor.py" >nul
copy /y "installer\bootstrap_deps.ps1" "!INSTDIR!\bootstrap_deps.ps1" >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "!INSTDIR!\bootstrap_deps.ps1" -AppDir "!INSTDIR!" -PinTaskbar 1
start "" "!INSTDIR!\ACTU.exe"
pause
