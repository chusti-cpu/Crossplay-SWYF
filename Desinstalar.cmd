@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Instalar.ps1" -Uninstall %*
set "result=%errorlevel%"
pause
exit /b %result%
