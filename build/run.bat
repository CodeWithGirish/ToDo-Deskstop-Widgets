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

taskkill /IM DesktopTodoWidget.exe /F >nul 2>&1
timeout /t 1 /nobreak >nul

start "" "%EXE%"
cd /d "%CALLER_DIR%"
exit /b 0
