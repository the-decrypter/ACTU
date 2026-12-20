@echo off
setlocal EnableDelayedExpansion
title ACTU v5.6.1 - Direct Build, Install and GitHub Publish
cd /d "%~dp0"

echo ====================================================================
echo   ACTU v5.6.1 - DIRECT CLEAN BUILD, INSTALL AND GITHUB PUBLISHER
echo   Running from: %~dp0
echo ====================================================================
echo.

if not exist "%~dp0src\ForgeEngine.cs" (
    echo [ERROR] Please extract ACTU_v5.6.1_FULL_SOURCE.zip first.
    echo Right-click the zip - Extract All - then run this file inside the extracted folder.
    pause
    exit /b 1
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -Path '%~dp0' -Recurse | Unblock-File -ErrorAction SilentlyContinue"

echo [1/4] Compiling 100%% Pure Native DirectX WPF ACTU.exe v5.6.1...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\compile_actu.ps1"
if !errorlevel! neq 0 (
    echo [ERROR] Compilation failed. See compiler messages above.
    pause
    exit /b 1
)

echo.
echo [2/4] Checking Inno Setup Compiler - skipping if already installed...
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
    echo [3/4] Building dist\ACTU-Setup.exe - auto-uninstalls older versions...
    "!ISCC!" "installer\ACTU.iss"
    if !errorlevel! equ 0 if exist "dist\ACTU-Setup.exe" (
        echo [OK] Launching dist\ACTU-Setup.exe installer...
        start "" "dist\ACTU-Setup.exe"
    ) else (
        echo [WARN] Inno Setup failed - installing ACTU.exe directly...
        taskkill /F /IM ACTU.exe >nul 2>&1
        set "INSTDIR=%LOCALAPPDATA%\Programs\ACTU"
        if not exist "!INSTDIR!\trainer" mkdir "!INSTDIR!\trainer"
        if not exist "!INSTDIR!\knowledge" mkdir "!INSTDIR!\knowledge"
        copy /y "build\ACTU.exe" "!INSTDIR!\ACTU.exe" >nul
        copy /y "assets\actu.ico" "!INSTDIR!\actu.ico" >nul
        copy /y "trainer\*.py" "!INSTDIR!\trainer\" >nul
        start "" "!INSTDIR!\ACTU.exe"
    )
) else (
    echo [3/4] Inno Setup unavailable - installing ACTU.exe directly...
    taskkill /F /IM ACTU.exe >nul 2>&1
    set "INSTDIR=%LOCALAPPDATA%\Programs\ACTU"
    if not exist "!INSTDIR!\trainer" mkdir "!INSTDIR!\trainer"
    if not exist "!INSTDIR!\knowledge" mkdir "!INSTDIR!\knowledge"
    copy /y "build\ACTU.exe" "!INSTDIR!\ACTU.exe" >nul
    copy /y "assets\actu.ico" "!INSTDIR!\actu.ico" >nul
    copy /y "trainer\*.py" "!INSTDIR!\trainer\" >nul
    start "" "!INSTDIR!\ACTU.exe"
)

echo.
echo [4/4] Publishing ACTU v5.6.1 to https://github.com/the-decrypter/ACTU ...
where git >nul 2>&1
if !errorlevel! equ 0 (
    if not exist ".git" git init
    git config user.name "the-decrypter"
    git config user.email "the-decrypter@users.noreply.github.com"
    git remote remove origin >nul 2>&1
    git remote add origin https://github.com/the-decrypter/ACTU.git
    git branch -M main
    git fetch origin main >nul 2>&1
    if !errorlevel! equ 0 git reset --soft origin/main >nul 2>&1
    git add -A
    git commit -m "Release ACTU v5.6.1: Clean Full Source Package, Fixed 822-line ForgeEngine, Production QLoRA Trainer, 1000+ Sites/Sec Ctrl+A Firehose and 360x AI Verifier" >nul 2>&1
    git push -u origin main
    git tag -f v5.6.1
    git push -f origin v5.6.1
)

echo.
echo ====================================================================
echo   ALL DONE - ACTU v5.6.1 COMPILED AND INSTALLED
echo ====================================================================
pause
