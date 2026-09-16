@echo off
setlocal EnableExtensions
set "CALLER_DIR=%CD%"
cd /d "%~dp0.."

call "%~dp0build.bat"
if errorlevel 1 (
  cd /d "%CALLER_DIR%"
  exit /b 1
)

call "%~dp0run.bat"
set "EXITCODE=%ERRORLEVEL%"
cd /d "%CALLER_DIR%"
exit /b %EXITCODE%
