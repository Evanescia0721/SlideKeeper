@echo off
setlocal

set "BASE_DIR=%~dp0"
set "EXE_PATH=%BASE_DIR%SlideKeeper.Agent.exe"

if not exist "%EXE_PATH%" (
    if exist "%BASE_DIR%SlideKeeper.Agent\bin\Release\net48\SlideKeeper.Agent.exe" (
        set "EXE_PATH=%BASE_DIR%SlideKeeper.Agent\bin\Release\net48\SlideKeeper.Agent.exe"
    ) else if exist "%BASE_DIR%SlideKeeper.Agent\bin\Debug\net48\SlideKeeper.Agent.exe" (
        set "EXE_PATH=%BASE_DIR%SlideKeeper.Agent\bin\Debug\net48\SlideKeeper.Agent.exe"
    ) else (
        echo ERROR: SlideKeeper.Agent.exe not found.
        pause
        exit /b 1
    )
)

powershell -NoProfile -ExecutionPolicy Bypass -Command "$exe = [System.IO.Path]::GetFullPath($env:EXE_PATH); $startup = [Environment]::GetFolderPath('Startup'); $lnk = Join-Path $startup 'SlideKeeper.Agent.lnk'; $ws = New-Object -ComObject WScript.Shell; $sc = $ws.CreateShortcut($lnk); $sc.TargetPath = $exe; $sc.WorkingDirectory = Split-Path -Parent $exe; $sc.Description = 'SlideKeeper Agent'; $sc.Save()"

if errorlevel 1 (
    echo ERROR: Failed to create startup shortcut.
    pause
    exit /b 1
)

echo DONE
pause
exit /b 0
