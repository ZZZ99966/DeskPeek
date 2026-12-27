@echo off
setlocal
cd /d "%~dp0"
set "F=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "M=%SystemRoot%\System32\WinMetadata"
if not exist "%F%\csc.exe" (
  echo .NET Framework 4.x x64 compiler is required.
  exit /b 1
)
if not exist "build" mkdir "build"
"%F%\csc.exe" /nologo /r:System.Web.Extensions.dll /codepage:65001 /target:winexe /platform:x64 /optimize+ /win32manifest:src\desktop.manifest /out:build\DeskPeek.exe ^
 /r:"%F%\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"%F%\System.Runtime.dll" /r:"%F%\System.Runtime.WindowsRuntime.dll" ^
 /r:"%M%\Windows.Foundation.winmd" /r:"%M%\Windows.Media.winmd" /r:"%M%\Windows.Storage.winmd" /r:"%M%\Windows.ApplicationModel.winmd" src\*.cs
if errorlevel 1 exit /b 1
start "" /wait "build\DeskPeek.exe" --check
if errorlevel 1 (
  echo DeskPeek self-test failed.
  exit /b 1
)
echo Build and self-test passed. Open build\DeskPeek.exe to start.
