@echo off
setlocal
set "ROOT=%~dp0"
set "EXE=%ROOT%src\AOOfflineServer.Launcher\bin\Debug\net9.0-windows\AOOfflineServer.Launcher.exe"

if not exist "%EXE%" (
    echo [AO Launcher] Building AOOfflineServer solution...
    dotnet build "%ROOT%AOOfflineServer.sln"
    if errorlevel 1 (
        echo [AO Launcher] Build failed!
        pause
        exit /b 1
    )
)

start "" "%EXE%"
