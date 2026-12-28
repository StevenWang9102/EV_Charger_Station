@echo off
setlocal
powershell.exe -ExecutionPolicy Bypass -File "%~dp0Start-Demo.ps1" -OpenBrowser
set "demoExit=%ERRORLEVEL%"
if not "%demoExit%"=="0" pause
exit /b %demoExit%
