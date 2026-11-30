@echo off
setlocal
cd /d "%~dp0"
set "PYEXE="
if exist ".venv\Scripts\python.exe" set "PYEXE=.venv\Scripts\python.exe"
if defined PYEXE goto :local
where py >nul 2>nul
if not errorlevel 1 goto :launcher
where python >nul 2>nul
if not errorlevel 1 goto :pathpython
echo Python 3 was not found. Install Python 3, then run setup_venv.bat.
pause
exit /b 1
:local
start "MHO984 Toolkit" /min "%PYEXE%" "%~dp0toolkit_launcher.py"
exit /b 0
:launcher
start "MHO984 Toolkit" /min py -3 "%~dp0toolkit_launcher.py"
exit /b 0
:pathpython
start "MHO984 Toolkit" /min python "%~dp0toolkit_launcher.py"
exit /b 0
