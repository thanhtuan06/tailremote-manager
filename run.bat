@echo off
chcp 65001 >nul
set "CLI=C:\Users\PC\AppData\Local\TailRemoteBuild\build-x64\Release\tailremote.com"

if not exist "%CLI%" (
    echo [LOI] Khong tim thay file: %CLI%
    pause
    exit /b 1
)

echo Dang khoi dong TailRemote...
"%CLI%" start

echo.
echo ==========================================
echo Link truy cap TailRemote cua ban:
"%CLI%" url
echo ==========================================
echo.
pause
