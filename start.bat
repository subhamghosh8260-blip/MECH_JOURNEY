@echo off
title MechJourney Server - Subham Ghosh
cd /d "%~dp0"
taskkill /F /IM MechJourney*.exe >nul 2>&1
if exist "bin\MechJourneyPortal.exe" del /F /Q "bin\MechJourneyPortal.exe" >nul 2>&1
if exist "bin\MechJourneyStart.exe" del /F /Q "bin\MechJourneyStart.exe" >nul 2>&1
if not exist "bin\MechJourneyRun.exe" (
    echo Building MechJourney...
    powershell -ExecutionPolicy Bypass -File build.ps1
    if errorlevel 1 pause & exit /b 1
)
echo Starting MechJourney...
"bin\MechJourneyRun.exe" 8080 --open
pause
