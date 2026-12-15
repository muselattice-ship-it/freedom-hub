@echo off
if not "%~1"=="" goto compat
start "" "%~dp0FreedomHub.exe" --demo
exit /b
:compat
call "%~dp0Browser.cmd" --demo %*
