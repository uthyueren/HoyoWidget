@echo off
rem Builds and runs HoyoWidget, writing all output to build.log next to this file.
cd /d "%~dp0"
rem Close a running copy so the build can overwrite it.
taskkill /IM HoyoWidget.exe /F >nul 2>&1
timeout /t 2 /nobreak >nul
set EXE=src\HoyoWidget\bin\Debug\net8.0-windows10.0.17763.0\HoyoWidget.exe
echo === %date% %time% === > build.log
dotnet --list-sdks >> build.log 2>&1
dotnet build src\HoyoWidget -c Debug >> build.log 2>&1
if not exist "%EXE%" (
  echo BUILD FAILED >> build.log
  exit /b 1
)
findstr /c:"Build succeeded" build.log >nul || (
  echo BUILD FAILED >> build.log
  exit /b 1
)
echo BUILD OK, starting app >> build.log
start "" "%EXE%"
timeout /t 6 /nobreak >nul
echo --- running check --- >> build.log
tasklist /FI "IMAGENAME eq HoyoWidget.exe" >> build.log 2>&1
