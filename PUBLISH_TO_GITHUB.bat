@echo off
setlocal
title ACTU - Publish Repository & Trigger GitHub Release
cd /d "%~dp0"

echo ====================================================================
echo   PUBLISH ACTU TO YOUR GITHUB REPOSITORY
echo ====================================================================
echo.
echo 1. Create a new empty repository on https://github.com/new named: ACTU
echo 2. Copy its HTTPS URL (e.g. https://github.com/YourName/ACTU.git)
echo.
set /p REPO_URL="Paste your GitHub repo URL here and press Enter: "

if "%REPO_URL%"=="" (
    echo Cancelled.
    pause
    exit /b 1
)

where git >nul 2>&1
if %errorlevel% neq 0 (
    echo Installing Git via winget...
    winget install -e --id Git.Git --accept-package-agreements --accept-source-agreements --silent
)

git init
git add .
git commit -m "Initial ACTU v1.0.0 release"
git branch -M main
git remote remove origin >nul 2>&1
git remote add origin "%REPO_URL%"
git push -u origin main
git tag v1.0.0
git push origin v1.0.0

echo.
echo ====================================================================
echo   DONE! GitHub Actions is now compiling ACTU-Setup.exe and publishing
echo   it to your GitHub Releases page automatically!
echo ====================================================================
pause
