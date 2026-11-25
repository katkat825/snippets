@echo off
rem Opens a scratch window to try pasting into, then starts Snippets.
start "" "%~dp0app\Snippets.exe" --testpad
timeout /t 1 /nobreak >nul
start "" "%~dp0app\Snippets.exe"
