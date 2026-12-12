@echo off
title CM Core
color 0B

echo.
echo  =============================
echo            CM CORE
echo  =============================
echo.

echo [1/3] Connecting to OpenBench...
ssh -t -o BatchMode=yes openbench "python3 ~/.local/bin/cm-core-unlock.py"

if errorlevel 1 (
    echo Connection or keyring unlock failed.
    pause
    exit /b 1
)

echo.
echo [2/3] Establishing secure tunnel...

start "OpenBench SSH Tunnel" /min ssh -N -o BatchMode=yes -o ExitOnForwardFailure=yes -o ServerAliveInterval=5 -o ServerAliveCountMax=3 -L 127.0.0.1:13389:127.0.0.1:3389 openbench

timeout /t 3 /nobreak >nul

echo [3/3] Launching Remote Desktop...

start "" mstsc "%~dp0OpenBench.rdp"

exit
