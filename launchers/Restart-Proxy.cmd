@echo off
chcp 65001 >nul
cd /d "%~dp0.."
echo [AgArmor] Restarting local routing proxy...
node bin\agarmor.mjs divert restart
node bin\agarmor.mjs divert status
echo.
echo Done. All subsequent requests use the active local proxy.
pause
