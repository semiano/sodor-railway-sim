@echo off
rem Double-click opens Episode Studio. Docker is opt-in with -Mode Remote.
rem Extra arguments are passed through, e.g. start-viewer.cmd -Mode Standalone
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-viewer.ps1" %*
if errorlevel 1 pause
