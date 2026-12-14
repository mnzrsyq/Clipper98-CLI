@echo off
setlocal
cd /d "%~dp0"
python run_autonomous.py %*
exit /b %ERRORLEVEL%
