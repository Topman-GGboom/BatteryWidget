@echo off
setlocal
cd /d "%~dp0"

rem Use the C# compiler that ships with the .NET Framework 4.x built into Windows
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo [ERROR] csc.exe from .NET Framework 4.x was not found.
  pause
  exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 /win32icon:src\app.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /out:BatteryWidget.exe src\*.cs
if errorlevel 1 (
  echo.
  echo [ERROR] Build failed.
  pause
  exit /b 1
)

echo.
echo Build succeeded: %CD%\BatteryWidget.exe
pause
