@echo off
setlocal
cd /d "%~dp0"

set "GAME=D:\SteamLibrary\steamapps\common\Sea Power"
set "MODS=%GAME%\Sea Power_Data\StreamingAssets"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo [X] .NET SDK not found. Install it from https://dotnet.microsoft.com/download then run this again.
  pause
  exit /b 1
)

if not exist "lib\AnchorChain.dll" (
  echo [X] Missing lib\AnchorChain.dll
  pause
  exit /b 1
)

if not exist "%GAME%\Sea Power_Data\Managed\UnityEngine.CoreModule.dll" (
  echo [X] Can't find the game's Managed folder. Check the GAME path at the top of build.bat.
  pause
  exit /b 1
)

dotnet build -c Release /p:SeaPowerDir="%GAME%"
if errorlevel 1 (
  echo.
  echo [X] Build failed. Copy the error lines above.
  pause
  exit /b 1
)

rem Package: dist\ProfileGenerator\{_info.ini, ProfileGenerator.dll}
if exist "dist\ProfileGenerator" rmdir /s /q "dist\ProfileGenerator"
mkdir "dist\ProfileGenerator"
copy /Y "modfiles\_info.ini" "dist\ProfileGenerator\_info.ini" >nul
copy /Y "bin\Release\net472\ProfileGenerator.dll" "dist\ProfileGenerator\ProfileGenerator.dll" >nul

if exist "%MODS%" (
  xcopy /E /I /Y "dist\ProfileGenerator" "%MODS%\ProfileGenerator" >nul
  echo.
  echo Installed to: %MODS%\ProfileGenerator
  echo Now start the game, open the Mods menu, and tick Profile Generator.
) else (
  echo.
  echo Built OK. The mod folder is: %~dp0dist\ProfileGenerator
)
pause
