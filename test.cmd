@echo off
setlocal
cd /d "%~dp0"
set "F=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "M=%SystemRoot%\System32\WinMetadata"
if not exist "%F%\csc.exe" (
  echo .NET Framework 4.x x64 compiler is required.
  exit /b 1
)
set "OUT=build"
set "FLAGS="
if /I "%~1"=="win11" (
  set "OUT=%OUT%\win11"
  set "FLAGS=/define:WIN11"
)
if not exist "%OUT%" mkdir "%OUT%"
"%F%\csc.exe" /nologo %FLAGS% /r:System.Web.Extensions.dll /codepage:65001 /target:exe /main:CabinetTests /platform:x64 /optimize+ /win32manifest:src\desktop.manifest /out:%OUT%\CabinetTests.exe ^
 /r:"%F%\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%F%\System.Runtime.dll" /r:"%F%\System.Runtime.WindowsRuntime.dll" ^
 /r:"%M%\Windows.Foundation.winmd" /r:"%M%\Windows.Media.winmd" /r:"%M%\Windows.Storage.winmd" /r:"%M%\Windows.ApplicationModel.winmd" src\*.cs tests\*.cs
if errorlevel 1 exit /b 1
cd "%OUT%"
if defined FLAGS (CabinetTests.exe) else (CabinetTests.exe %*)
