@echo off
@chcp 65001 >nul
setlocal DisableDelayedExpansion
if "%~1"=="" (
  start "" "%~dp0..\绯夜.exe" --codex
) else (
  start "" "%~dp0..\绯夜.exe" --codex "%~f1"
)
endlocal
