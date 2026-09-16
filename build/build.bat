@echo off
setlocal EnableExtensions
set "CALLER_DIR=%CD%"
cd /d "%~dp0.."

echo Stopping DesktopTodoWidget if it is running...
taskkill /IM DesktopTodoWidget.exe /F >nul 2>&1
timeout /t 2 /nobreak >nul

echo Publishing standalone exe...
dotnet publish "DesktopTodoWidget\DesktopTodoWidget.csproj" -c Release -r win-x64
if errorlevel 1 (
  echo Publish failed.
  cd /d "%CALLER_DIR%"
  exit /b 1
)

echo Published:
echo   %cd%\DesktopTodoWidget\bin\Release\net8.0-windows\win-x64\publish\DesktopTodoWidget.exe
cd /d "%CALLER_DIR%"
exit /b 0
