@echo off
rem Builds both release versions of HoyoWidget into the dist folder:
rem   dist\portable\HoyoWidget.exe          single file, no install needed
rem   dist\installer\HoyoWidget-win-Setup.exe  installer (Start menu, uninstaller, auto-update)
rem Output goes to release.log.
setlocal
cd /d "%~dp0"
set VERSION=0.1.0
set PROJ=src\HoyoWidget
echo === %date% %time% === > release.log
if exist dist rmdir /s /q dist

echo --- [1/4] Portable single-file exe --- >> release.log
dotnet publish %PROJ% -c Release -r win-x64 --self-contained true -p:Version=%VERSION% -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist\portable >> release.log 2>&1
if not exist dist\portable\HoyoWidget.exe goto fail

echo --- [2/4] Publish for installer --- >> release.log
if exist publish\installer rmdir /s /q publish\installer
dotnet publish %PROJ% -c Release -r win-x64 --self-contained true -p:Version=%VERSION% -p:DebugType=none -o publish\installer >> release.log 2>&1
if not exist publish\installer\HoyoWidget.exe goto fail

echo --- [3/4] Velopack tool (vpk) --- >> release.log
dotnet tool update -g vpk --version 1.2.161 >> release.log 2>&1
set PATH=%PATH%;%USERPROFILE%\.dotnet\tools

echo --- [4/4] Build installer --- >> release.log
vpk pack --packId HoyoWidget --packVersion %VERSION% --packDir publish\installer --mainExe HoyoWidget.exe --packTitle HoyoWidget --icon %PROJ%\Assets\app.ico --outputDir dist\installer >> release.log 2>&1
if not exist dist\installer\HoyoWidget-win-Setup.exe goto fail

echo RELEASE OK >> release.log
exit /b 0

:fail
echo RELEASE FAILED >> release.log
exit /b 1
