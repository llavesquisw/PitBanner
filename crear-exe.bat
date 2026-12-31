@echo off
cd /d "%~dp0"
echo Generando PitBanner.exe...
if exist dist rmdir /s /q dist
dotnet publish PitBanner.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
if errorlevel 1 (
  echo.
  echo No se ha podido generar. Copia el error de arriba.
  pause
  exit /b 1
)
echo.
echo Listo: dist\PitBanner.exe
explorer dist
pause
