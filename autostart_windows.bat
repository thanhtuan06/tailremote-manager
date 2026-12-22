@echo off
chcp 65001 >nul
set "REG_KEY=HKCU\Software\Microsoft\Windows\CurrentVersion\Run"
set "APP_NAME=TailRemote"
set "APP_CMD=\"C:\Users\PC\AppData\Local\TailRemoteBuild\build-x64\Release\tailremote.com\" start"

:MENU
cls
echo ==========================================
echo   CAI DAT KHOI DONG CUNG WINDOWS - TAILREMOTE
echo ==========================================
echo 1. BAT khoi dong cung Windows
echo 2. TAT khoi dong cung Windows
echo 3. Thoat
echo.
set /p choice=Chon (1/2/3): 

if "%choice%"=="1" (
    reg add "%REG_KEY%" /v "%APP_NAME%" /t REG_SZ /d "%APP_CMD%" /f >nul
    if %errorlevel% equ 0 (
        echo [OK] Da BAT khoi dong TailRemote cung Windows!
    ) else (
        echo [LOI] Khong the ghi Registry.
    )
    pause
    goto MENU
)
if "%choice%"=="2" (
    reg delete "%REG_KEY%" /v "%APP_NAME%" /f >nul 2>&1
    echo [OK] Da TAT khoi dong cung Windows.
    pause
    goto MENU
)
if "%choice%"=="3" exit /b 0
goto MENU
