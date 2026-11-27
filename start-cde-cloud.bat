@echo off
title OpenBIM CDE - Servidor + Tunel Remoto Cloudflare
echo ======================================================================
echo    OpenBIM CDE (Common Data Environment) - Modo Remoto Cloudflare
echo ======================================================================
echo.
echo [1/2] Iniciando servidor CDE en segundo plano (http://localhost:5000)...
start "RevitCDE.Server" dotnet run --project "%~dp0src\RevitCDE.Server\RevitCDE.Server.csproj" --urls "http://localhost:5000"
timeout /t 4 /nobreak >nul

echo [2/2] Estableciendo tunel HTTPS publico con Cloudflare...
echo.
echo ======================================================================
echo    Copia la URL que termine en .trycloudflare.com y usala en:
echo    1. El plugin de Revit en la segunda computadora (Servidor CDE)
echo    2. El navegador web de cualquier dispositivo para el visor 3D
echo ======================================================================
echo.
"%~dp0tools\cloudflared.exe" tunnel --url http://localhost:5000
pause
