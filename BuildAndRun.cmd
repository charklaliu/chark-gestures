@echo off
cd /d "%~dp0"
call build.cmd
if errorlevel 1 (
 echo Exit Chark Gestures from the tray before rebuilding.
 pause
 exit /b 1
)
call Settings.cmd
