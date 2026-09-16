@echo off
setlocal EnableExtensions
set "CALLER_DIR=%CD%"
cd /d "%~dp0.."

set "EXE=%CD%\DesktopTodoWidget\bin\Release\net8.0-windows\win-x64\publish\DesktopTodoWidget.exe"

if not exist "%EXE%" (
  echo DesktopTodoWidget.exe not found. Run build.bat first.
  cd /d "%CALLER_DIR%"
  exit /b 1
)

for /f "usebackq delims=" %%I in (`powershell -NoProfile -Command "[Environment]::GetFolderPath('Startup')"`) do set "STARTUP=%%I"
if not defined STARTUP (
  echo Could not resolve the shell:startup folder.
  cd /d "%CALLER_DIR%"
  exit /b 1
)

set "SHORTCUT=%STARTUP%\DesktopTodoWidget.lnk"

powershell -NoProfile -Command ^
  "$s = (New-Object -ComObject WScript.Shell).CreateShortcut($env:SHORTCUT);" ^
  "$s.TargetPath = $env:EXE;" ^
  "$s.WorkingDirectory = Split-Path -Parent $env:EXE;" ^
  "$s.Description = 'Desktop Todo Widget';" ^
  "$s.Save()"
if errorlevel 1 (
  echo Failed to create shortcut in the Startup folder.
  cd /d "%CALLER_DIR%"
  exit /b 1
)

if not exist "%SHORTCUT%" (
  echo Failed to create shortcut in the Startup folder.
  cd /d "%CALLER_DIR%"
  exit /b 1
)

echo Copied shortcut to shell:startup:
echo   %SHORTCUT%
echo Target:
echo   %EXE%

cd /d "%CALLER_DIR%"
exit /b 0
