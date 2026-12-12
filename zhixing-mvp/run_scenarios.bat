@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0"
if exist "..\.venv\Scripts\python.exe" (
    "..\.venv\Scripts\python.exe" -B -u scenario_server.py
) else (
    python -B -u scenario_server.py
)
if errorlevel 1 pause
