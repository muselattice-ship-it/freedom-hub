@echo off
setlocal
cd /d "%~dp0"
if exist "runtime\python.exe" (
  "runtime\python.exe" -E -s -S -X utf8 hub.py %*
  goto done
)
for %%P in ("%USERPROFILE%\AppData\Local\Programs\Python\Python311\python.exe" "%USERPROFILE%\AppData\Local\Programs\Python\Python312\python.exe" "%USERPROFILE%\AppData\Local\Programs\Python\Python313\python.exe") do (
  if exist "%%~P" (
    "%%~P" hub.py %*
    goto done
  )
)
python.exe -c "import sys,sqlite3;sys.exit(sys.version_info < (3,9))" >nul 2>&1
if errorlevel 1 goto launcher
python.exe hub.py %*
goto done
:launcher
py -3 hub.py %*
:done
if errorlevel 1 pause

