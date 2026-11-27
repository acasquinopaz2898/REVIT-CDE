@echo off
title Subir OpenBIM CDE a GitHub (REVIT-CDE)
cd /d "%~dp0"
echo ======================================================================
echo    Subiendo proyecto a: https://github.com/acasquinopaz2898/REVIT-CDE
echo ======================================================================
echo.
git push -u origin main
echo.
if %ERRORLEVEL% EQU 0 (
    echo ======================================================================
    echo    EXITO! Ya esta subido a GitHub. Ahora puedes desplegar en Railway.
    echo ======================================================================
) else (
    echo Ocurrio un error al subir. Revisa el mensaje de arriba.
)
pause
