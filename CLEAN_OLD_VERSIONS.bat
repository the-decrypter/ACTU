@echo off
title ACTU - Uninstall All Older Versions
echo Cleaning all older ACTU and AI Forge Studio installations...
echo (Your GGUF models, trained AIs, chats, and knowledge folder are preserved!)
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command ^
  "Stop-Process -Name 'ACTU','AI-Forge-Studio','llama-server' -Force -ErrorAction SilentlyContinue;" ^
  "foreach ($h in @('HKCU:','HKLM:')) { $k = $h + '\Software\Microsoft\Windows\CurrentVersion\Uninstall\{7B4E2D90-9F42-4D8E-A183-6C9F3A1120AC}_is1'; if (Test-Path $k) { $u = (Get-ItemProperty $k).UninstallString -replace '\"',''; if ($u -and (Test-Path $u)) { Start-Process $u -ArgumentList '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES' -Wait; while (Get-Process | Where-Object { $_.ProcessName -like '_iu*' }) { Start-Sleep -Milliseconds 250 } } } };" ^
  "Remove-Item \"$env:LOCALAPPDATA\Programs\AI-Forge-Studio\" -Recurse -Force -ErrorAction SilentlyContinue;" ^
  "Remove-Item \"$env:USERPROFILE\Desktop\AI Forge Studio.lnk\" -Force -ErrorAction SilentlyContinue;" ^
  "Remove-Item \"$env:APPDATA\Microsoft\Windows\Start Menu\Programs\AI Forge Studio.lnk\" -Force -ErrorAction SilentlyContinue;" ^
  "Remove-Item \"$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup\AI Forge Studio.lnk\" -Force -ErrorAction SilentlyContinue;" ^
  "Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AIForgeStudio' -Recurse -Force -ErrorAction SilentlyContinue;" ^
  "Write-Host 'ALL OLDER VERSIONS REMOVED CLEANLY!' -ForegroundColor Green"
pause
