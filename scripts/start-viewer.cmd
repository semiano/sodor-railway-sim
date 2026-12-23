@echo off
rem Double-click launcher: starts the Docker server and the connected 3D viewer.
rem Extra arguments are passed through, e.g. start-viewer.cmd -Mode Standalone
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-viewer.ps1" %*
if errorlevel 1 pause
