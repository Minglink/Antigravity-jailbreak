@echo off
chcp 65001 >nul
if "%~1"=="" (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\scripts\win\safe-upgrade.ps1"
) else (
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\scripts\win\safe-upgrade.ps1" -Target "%~1"
)
