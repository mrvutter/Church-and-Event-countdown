@echo off
:: Builds ONE file, dist\ChurchCountdownTimer-Setup.exe. That file is the app, the installer and the updater:
:: run it on any church PC and it offers to install or update (no admin password, no .NET install needed).

echo.
echo ==================================================
echo  Church Countdown Timer - Build
echo ==================================================
echo.

dotnet --version >nul 2>&1
if errorlevel 1 (
    echo ERROR: .NET 8 SDK is not installed. Get it from https://dotnet.microsoft.com/download
    pause
    exit /b 1
)

if exist dist rmdir /s /q dist
dotnet publish ChurchCountdownTimer\ChurchCountdownTimer.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none -o dist
if errorlevel 1 (
    echo ERROR: Build failed!
    pause
    exit /b 1
)
move /y dist\ChurchCountdownTimer.exe dist\ChurchCountdownTimer-Setup.exe >nul

echo.
echo BUILD COMPLETE: dist\ChurchCountdownTimer-Setup.exe
echo Copy that one file to the church PC and double-click it to install or update.
echo.
pause
