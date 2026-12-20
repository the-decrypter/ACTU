@echo off
setlocal EnableDelayedExpansion
title ACTU v4.0.1 - Push Release to GitHub (the-decrypter/ACTU)
cd /d "%~dp0"

if not exist "%~dp0src\Program.cs" (
    echo [ERROR] Please extract ACTU-v4.0.1-Ultimate-Kit.zip first!
    pause
    exit /b 1
)

echo ====================================================================
echo   PUBLISHING ACTU v4.0.1 TO https://github.com/the-decrypter/ACTU
echo ====================================================================
echo.

if not exist ".git" git init
git config user.name "the-decrypter"
git config user.email "the-decrypter@users.noreply.github.com"
git remote remove origin >nul 2>&1
git remote add origin https://github.com/the-decrypter/ACTU.git
git branch -M main

echo [1/3] Syncing branch history with GitHub...
git fetch origin main >nul 2>&1
if !errorlevel! equ 0 git reset --soft origin/main >nul 2>&1

echo [2/3] Committing ACTU v4.0.1 (14 Native WPF Modules + 10-Source Timed Scraper + Auto-Uninstaller)...
git add -A
git commit -m "Release ACTU v4.0.1: 14 Native WPF Modules, 10-Source Timed Knowledge Scraper saving to app knowledge folder, Live SSE Streaming, Local OpenAI API Server, Multi-Agent Crew, Utility Toolbox and Auto-Uninstalling Setup"

echo [3/3] Pushing main and tag v4.0.1 to trigger GitHub Releases build...
git push -u origin main
if !errorlevel! neq 0 ( echo [ERROR] git push main failed. & pause & exit /b 1 )
git tag -f v4.0.1
git push -f origin v4.0.1
if !errorlevel! neq 0 ( echo [ERROR] git push tag v4.0.1 failed. & pause & exit /b 1 )

echo.
echo ====================================================================
echo   SUCCESS! ACTU v4.0.1 is live on GitHub!
echo   Actions build : https://github.com/the-decrypter/ACTU/actions
echo   Release page  : https://github.com/the-decrypter/ACTU/releases
echo ====================================================================
pause
