@echo off
title OpenBIM CDE - Servidor Local (http://localhost:5000)
cd /d "%~dp0src\RevitCDE.Server"
echo ======================================================================
echo    OpenBIM CDE - Servidor Local + Portal Cliente
echo    - Panel CDE Interno : http://localhost:5000/federation.html
echo    - Portal Cliente    : http://localhost:5000/client.html
echo ======================================================================
dotnet run --urls "http://localhost:5000"
pause
