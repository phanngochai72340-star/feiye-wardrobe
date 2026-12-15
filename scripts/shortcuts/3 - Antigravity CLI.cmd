@echo off
@chcp 65001 >nul
setlocal DisableDelayedExpansion
if "%~1"=="" (
  start "" "%~dp0..\绯夜.exe" --agy
) else (
  start "" "%~dp0..\绯夜.exe" --agy "%~f1"
)
endlocal
