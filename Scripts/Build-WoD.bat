@echo off
setlocal

rem ============================================================
rem  Build-WoD.bat - War of Dawn client build helper
rem
rem  Equivalent to Scripts\Build.ps1 but only builds the targets
rem  used by the War of Dawn mod, using dotnet publish directly
rem  (no PowerShell 7 required).
rem
rem  Usage:
rem    Build-WoD.bat            Build all targets (net48 + net8)
rem    Build-WoD.bat net48      Build only WindowsGL net48 (clientogl.exe)
rem    Build-WoD.bat net8       Build only the two net8 targets
rem    Build-WoD.bat deploy     Build all targets, then sync to the mod folder
rem
rem  Output:  Compiled\Resources\  (same layout as official Build.ps1)
rem ============================================================

set "REPO=%~dp0.."
set "PUBLISH_ARGS=--graph -property:SatelliteResourceLanguages=en"

rem CHANGE THIS if your mod is installed elsewhere:
set "MOD_DIR=D:\CnC：War of Dawn vR1.0.0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] dotnet not found in PATH. Install the .NET SDK first.
    exit /b 1
)

set "MODE=%~1"
if "%MODE%"=="" set "MODE=all"

if /i "%MODE%"=="net48" goto build_net48
if /i "%MODE%"=="net8" goto build_net8
if /i "%MODE%"=="deploy" goto build_net48
if /i "%MODE%"=="all" goto build_net48

echo [ERROR] Unknown argument: %MODE%
echo Usage: Build-WoD.bat [net48|net8|deploy|all]
exit /b 1

:build_net48
echo.
echo === [1/3] WindowsGL net48 (clientogl.exe used by the mod) ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c WindowsGLRelease -f net48 -o "%REPO%\Compiled\Resources\Binaries\OpenGL" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto fail
if /i "%MODE%"=="net48" goto done

:build_net8
echo.
echo === [2/3] WindowsGL net8.0-windows ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c WindowsGLRelease -f net8.0-windows -o "%REPO%\Compiled\Resources\BinariesNET8\OpenGL" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto fail
if /i "%MODE%"=="net8" goto done

echo.
echo === [3/3] UniversalGL net8.0 ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c UniversalGLRelease -f net8.0 -o "%REPO%\Compiled\Resources\BinariesNET8\UniversalGL" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto fail

:done
echo.
echo === Build finished. Output: %REPO%\Compiled\Resources ===

if /i "%MODE%"=="deploy" goto deploy
exit /b 0

:deploy
echo.
echo === Syncing Compiled\Resources to mod: %MOD_DIR% ===
robocopy "%REPO%\Compiled\Resources\Binaries" "%MOD_DIR%\Resources\Binaries" /E /NFL /NDL /NJH /NJS
if errorlevel 8 goto fail
robocopy "%REPO%\Compiled\Resources\BinariesNET8" "%MOD_DIR%\Resources\BinariesNET8" /E /NFL /NDL /NJH /NJS
if errorlevel 8 goto fail
copy /y "%REPO%\Compiled\Resources\clientogl.exe" "%MOD_DIR%\Resources\clientogl.exe" >nul
copy /y "%REPO%\Compiled\Resources\clientogl.exe.config" "%MOD_DIR%\Resources\clientogl.exe.config" >nul
copy /y "%REPO%\Compiled\Resources\clientogl.pdb" "%MOD_DIR%\Resources\clientogl.pdb" >nul
echo === Deploy complete. Launch the mod to test. ===
exit /b 0

:fail
echo.
echo [ERROR] Build failed. See the output above.
exit /b 1