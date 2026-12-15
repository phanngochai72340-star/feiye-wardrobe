@echo off
@chcp 65001 >nul
setlocal DisableDelayedExpansion
start "" "%~dp0..\绯夜.exe" --wall
endlocal
