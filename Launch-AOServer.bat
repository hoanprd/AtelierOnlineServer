@echo off
setlocal
set "ROOT=%~dp0"
set "EXE=%ROOT%src\AOPrivateServer.Launcher\bin\Debug\net9.0-windows\AOPrivateServer.Launcher.exe"

if not exist "%EXE%" (
    echo [AO Launcher] Building AOPrivateServer solution...
    dotnet build "%ROOT%AOPrivateServer.sln"
    if errorlevel 1 (
        echo [AO Launcher] Build failed!
        pause
        exit /b 1
    )
)

start "" "%EXE%"
