@echo off
setlocal EnableDelayedExpansion
title ACTU v1.1.0 - Push Update to GitHub (the-decrypter/ACTU)
cd /d "%~dp0"

if not exist "%~dp0src\Program.cs" (
    echo [ERROR] Please extract ACTU-v1.1.0-Update-Kit.zip first!
    pause
    exit /b 1
)

echo ====================================================================
echo   PUBLISHING ACTU v1.1.0 TO https://github.com/the-decrypter/ACTU
echo ====================================================================
echo.

if not exist ".git" git init
git config user.name "the-decrypter"
git config user.email "the-decrypter@users.noreply.github.com"

git remote remove origin >nul 2>&1
git remote add origin https://github.com/the-decrypter/ACTU.git
git branch -M main

echo [1/3] Fetching existing main history from GitHub...
git fetch origin main >nul 2>&1
if !errorlevel! equ 0 (
    git reset --soft origin/main >nul 2>&1
)

echo [2/3] Committing ACTU v1.1.0 (Real Neural Weight Trainer + Clean DPI UI)...
git add -A
git commit -m "Release ACTU v1.1.0: Real Teacher-to-Student Weight Training, Live ETA, Clean Responsive UI"

echo [3/3] Pushing main and tag v1.1.0 to trigger automatic ACTU-Setup.exe build...
git push -u origin main
if !errorlevel! neq 0 (
    echo [ERROR] git push main failed. Check GitHub login or messages above.
    pause
    exit /b 1
)

git tag -f v1.1.0
git push -f origin v1.1.0
if !errorlevel! neq 0 (
    echo [ERROR] git push tag v1.1.0 failed.
    pause
    exit /b 1
)

echo.
echo ====================================================================
echo   SUCCESS! ACTU v1.1.0 is live on GitHub!
echo   Actions build : https://github.com/the-decrypter/ACTU/actions
echo   Release page  : https://github.com/the-decrypter/ACTU/releases
echo   (Your installed ACTU v1.0.0 will now detect v1.1.0 automatically!)
echo ====================================================================
pause
