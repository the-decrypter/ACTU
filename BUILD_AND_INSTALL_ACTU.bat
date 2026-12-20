@echo off
setlocal EnableDelayedExpansion
title ACTU - Build Native EXE & Inno Setup Installer
cd /d "%~dp0"

if not exist "%~dp0src\Program.cs" (
    echo.
    echo ====================================================================
    echo   STOP! YOU ARE RUNNING THIS FROM INSIDE THE ZIP FILE!
    echo ====================================================================
    echo.
    echo   Right-click ACTU-v1.0.0-Windows-Kit.zip, click "Extract All...",
    echo   then double-click BUILD_AND_INSTALL_ACTU.bat in the extracted folder.
    echo.
    pause
    exit /b 1
)

echo ====================================================================
echo   ACTU (AI Creation Tool for the User) v1.0.0
echo   Native Windows .EXE + Professional Inno Setup Installer Builder
echo ====================================================================
echo.

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -Path '%~dp0' -Recurse | Unblock-File -ErrorAction SilentlyContinue"

if not exist "build" mkdir build
if not exist "dist" mkdir dist

echo [1/3] Compiling pure native Windows ACTU.exe (Zero HTML, Zero Browser)...
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FX=C:\Windows\Microsoft.NET\Framework64\v4.0.30319"

if not exist "!CSC!" (
    echo [ERROR] Windows .NET 4.x compiler not found at !CSC!
    pause
    exit /b 1
)

"!CSC!" /nologo /optimize /platform:x64 /target:winexe /out:"build\ACTU.exe" ^
    /win32icon:"assets\actu.ico" ^
    /reference:"!FX!\System.dll" ^
    /reference:"!FX!\System.Core.dll" ^
    /reference:"!FX!\System.Drawing.dll" ^
    /reference:"!FX!\System.Windows.Forms.dll" ^
    /reference:"!FX!\System.Web.Extensions.dll" ^
    "src\Theme.cs" "src\HardwareEngine.cs" "src\LlamaEngine.cs" "src\ToolsAndMemory.cs" "src\ForgeEngine.cs" "src\GpuUnlockEngine.cs" "src\AutoUpdater.cs" "src\MainForm.cs" "src\Program.cs"

if !errorlevel! neq 0 (
    echo.
    echo [ERROR] ACTU.exe compilation failed! See compiler lines above.
    pause
    exit /b 1
)
echo [OK] Compiled native executable: build\ACTU.exe
echo.

echo [2/3] Locating Inno Setup Compiler (skipping install if already installed)...
set "ISCC="
if exist "C:\Program Files\Inno Setup 7\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 7\ISCC.exe"
if not defined ISCC if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe"
if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"

if not defined ISCC (
    echo Inno Setup not found -- installing Inno Setup 7 automatically via winget...
    winget install --id JRSoftware.InnoSetup.7 -e --accept-package-agreements --accept-source-agreements --silent
    if exist "C:\Program Files\Inno Setup 7\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 7\ISCC.exe"
    if not defined ISCC if exist "%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe"
)

if defined ISCC (
    echo [OK] Found Inno Setup: !ISCC!
    echo [3/3] Compiling professional Windows Setup Installer: dist\ACTU-Setup.exe ...
    "!ISCC!" "installer\ACTU.iss"
    if !errorlevel! equ 0 if exist "dist\ACTU-Setup.exe" (
        echo.
        echo ====================================================================
        echo   SUCCESS! Built: dist\ACTU-Setup.exe
        echo   Launching the ACTU Windows Installer now...
        echo ====================================================================
        start "" "dist\ACTU-Setup.exe"
        exit /b 0
    )
)

echo.
echo [INFO] Inno Setup was not available, so installing ACTU.exe directly...
set "INSTDIR=%LOCALAPPDATA%\Programs\ACTU"
if not exist "!INSTDIR!" mkdir "!INSTDIR!"
copy /y "build\ACTU.exe" "!INSTDIR!\ACTU.exe" >nul
copy /y "assets\actu.ico" "!INSTDIR!\actu.ico" >nul
copy /y "installer\bootstrap_deps.ps1" "!INSTDIR!\bootstrap_deps.ps1" >nul
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "!INSTDIR!\bootstrap_deps.ps1" -AppDir "!INSTDIR!" -PinTaskbar 1
start "" "!INSTDIR!\ACTU.exe"
pause
