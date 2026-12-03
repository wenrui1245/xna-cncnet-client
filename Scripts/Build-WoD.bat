@echo off
setlocal

rem ============================================================
rem  Build-WoD.bat - War of Dawn client build helper
rem
rem  Builds ALL engine executables via dotnet publish (equivalent
rem  to Scripts\Build.ps1, no PowerShell 7 required):
rem    clientdx.exe  (WindowsDX  net48)  <- WDLauncher usually picks this one
rem    clientogl.exe (WindowsGL  net48)
rem    clientxna.exe (WindowsXNA net48, x86)
rem    + net8 builds into BinariesNET8 (OpenGL / UniversalGL)
rem
rem  Usage:
rem    Build-WoD.bat            Build everything
rem    Build-WoD.bat dx         Only clientdx.exe (WindowsDX net48)
rem    Build-WoD.bat ogl        Only clientogl.exe (WindowsGL net48)
rem    Build-WoD.bat xna        Only clientxna.exe (WindowsXNA net48)
rem    Build-WoD.bat net8       Only the two net8 targets
rem    Build-WoD.bat deploy     Build everything, then sync to the mod folder
rem
rem  Output:  Compiled\Resources\  (same layout as official Build.ps1)
rem ============================================================

set "REPO=%~dp0.."

rem CHANGE THIS if your mod is installed elsewhere:
set "MOD_DIR=D:\CnC：War of Dawn vR1.0.0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] dotnet not found in PATH. Install the .NET SDK first.
    exit /b 1
)

set "MODE=%~1"
if "%MODE%"=="" set "MODE=all"

if /i "%MODE%"=="dx" goto build_dx
if /i "%MODE%"=="ogl" goto build_ogl
if /i "%MODE%"=="xna" goto build_xna
if /i "%MODE%"=="net8" goto build_net8
if /i "%MODE%"=="deploy" goto build_dx
if /i "%MODE%"=="all" goto build_dx

echo [ERROR] Unknown argument: %MODE%
echo Usage: Build-WoD.bat [dx|ogl|xna|net8|deploy|all]
exit /b 1

:build_dx
echo.
echo === [1/5] WindowsDX net48 (clientdx.exe - the exe WDLauncher usually picks) ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c WindowsDXRelease -f net48 -o "%REPO%\Compiled\Resources\Binaries\Windows" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto fail
if /i "%MODE%"=="dx" goto done

:build_ogl
echo.
echo === [2/5] WindowsGL net48 (clientogl.exe) ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c WindowsGLRelease -f net48 -o "%REPO%\Compiled\Resources\Binaries\OpenGL" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto fail
if /i "%MODE%"=="ogl" goto done

:build_xna
echo.
echo === [3/5] WindowsXNA net48 (clientxna.exe, x86) ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c WindowsXNARelease -f net48 -o "%REPO%\Compiled\Resources\Binaries\XNA" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto fail
if /i "%MODE%"=="xna" goto done

:build_net8
echo.
echo === [4/5] WindowsGL net8.0-windows ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c WindowsGLRelease -f net8.0-windows -o "%REPO%\Compiled\Resources\BinariesNET8\OpenGL" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto net8_warn
if /i "%MODE%"=="net8" goto done

echo.
echo === [5/5] UniversalGL net8.0 ===
dotnet publish "%REPO%\DXMainClient\DXMainClient.csproj" --graph -c UniversalGLRelease -f net8.0 -o "%REPO%\Compiled\Resources\BinariesNET8\UniversalGL" -property:SatelliteResourceLanguages=en
if errorlevel 1 goto net8_warn

goto done

:net8_warn
echo.
echo [WARNING] A net8 target failed to build (this is a known issue with the
echo common-assemblies move target; net8 binaries are optional - the mod runs
echo on the net48 executables). Continuing with net48 results.

:done
echo.
echo === Build finished. Output: %REPO%\Compiled\Resources ===

if /i "%MODE%"=="deploy" goto deploy
if /i "%MODE%"=="net8" exit /b 1
exit /b 0

:deploy
echo.
echo === Syncing to mod: %MOD_DIR% ===
robocopy "%REPO%\Compiled\Resources\Binaries" "%MOD_DIR%\Resources\Binaries" /E /NFL /NDL /NJH /NJS
if errorlevel 8 goto fail
if exist "%REPO%\Compiled\Resources\BinariesNET8" (
    robocopy "%REPO%\Compiled\Resources\BinariesNET8" "%MOD_DIR%\Resources\BinariesNET8" /E /NFL /NDL /NJH /NJS
    if errorlevel 8 goto fail
)
copy /y "%REPO%\Compiled\Resources\clientdx.exe" "%MOD_DIR%\Resources\clientdx.exe" >nul
copy /y "%REPO%\Compiled\Resources\clientdx.exe.config" "%MOD_DIR%\Resources\clientdx.exe.config" >nul
copy /y "%REPO%\Compiled\Resources\clientdx.pdb" "%MOD_DIR%\Resources\clientdx.pdb" >nul
copy /y "%REPO%\Compiled\Resources\clientogl.exe" "%MOD_DIR%\Resources\clientogl.exe" >nul
copy /y "%REPO%\Compiled\Resources\clientogl.exe.config" "%MOD_DIR%\Resources\clientogl.exe.config" >nul
copy /y "%REPO%\Compiled\Resources\clientogl.pdb" "%MOD_DIR%\Resources\clientogl.pdb" >nul
copy /y "%REPO%\Compiled\Resources\clientxna.exe" "%MOD_DIR%\Resources\clientxna.exe" >nul
copy /y "%REPO%\Compiled\Resources\clientxna.exe.config" "%MOD_DIR%\Resources\clientxna.exe.config" >nul
copy /y "%REPO%\Compiled\Resources\clientxna.pdb" "%MOD_DIR%\Resources\clientxna.pdb" >nul
echo === Deploy complete. Launch the mod to test. ===
exit /b 0

:fail
echo.
echo [ERROR] Build failed. See the output above.
exit /b 1