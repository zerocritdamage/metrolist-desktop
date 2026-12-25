@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"

rem ============================================================================
rem  Metrolist Desktop - Clean Windows Build Script (zerocritdamage)
rem  Usage:
rem    build.bat                 -> Centered interactive menu loop (1-7, Q)
rem    build.bat --nopause       -> Build PROD (Clean release, backwards-compatible)
rem    build.bat --prod          -> Build PROD (bin\Metrolist.exe)
rem    build.bat --dev           -> Build DEV  (bin\Metrolist-Dev.exe)
rem    build.bat --both          -> Build PROD + DEV side-by-side
rem    build.bat --plugins [id]  -> Build all plugins or a single plugin (bin\plugins\)
rem    build.bat --verify        -> Run release verification suite (scripts\verify-release.ps1)
rem    build.bat --package       -> Build PROD and package portable ZIP + SHA256SUMS (scripts\package-release.ps1)
rem    build.bat --test          -> Run headless core logic unit tests (scripts\run-tests.ps1)
rem  Optional Authenticode signing:
rem    set METROLIST_SIGN_PFX=path\to\cert.pfx
rem    set METROLIST_SIGN_PASS=password (if any)
rem ============================================================================

set MODE=
set NOPAUSE=0
set PLUGIN_FILTER=

:parse_args
if "%~1"=="" goto args_done
if /i "%~1"=="--nopause" set NOPAUSE=1
if /i "%~1"=="--prod" set MODE=PROD
if /i "%~1"=="--dev" set MODE=DEV
if /i "%~1"=="--both" set MODE=BOTH
if /i "%~1"=="--plugins" (
    set MODE=PLUGINS
    set "NEXT_ARG=%~2"
    if not "!NEXT_ARG!"=="" (
        if not "!NEXT_ARG:~0,1!"=="-" (
            set "PLUGIN_FILTER=!NEXT_ARG!"
            shift
        )
    )
)
if /i "%~1"=="--verify" set MODE=VERIFY
if /i "%~1"=="--package" set MODE=PACKAGE
if /i "%~1"=="--test" set MODE=TEST
shift
goto parse_args

:args_done
if not "%MODE%"=="" goto cli_run
if "%NOPAUSE%"=="1" (
    set MODE=PROD
    goto cli_run
)

chcp 65001 >nul 2>nul
title Metrolist Desktop - Build ^& Release Manager
mode con: cols=96 lines=32 >nul 2>nul
color 0F 2>nul
set "PAD=            "
set "BS="
for /f %%A in ('forfiles /p "%~dp0." /m "%~nx0" /c "cmd /c echo 0x08" 2^>nul') do set "BS=%%A"
set "LAST_MSG=Ready. Choose an action below."

:menu_loop
cls
set "ST_PROD=None "
if exist "bin\Metrolist.exe" set "ST_PROD=Ready"
set "ST_DEV=None "
if exist "bin\Metrolist-Dev.exe" set "ST_DEV=Ready"
set "ST_ZIP=None "
if exist "dist\Metrolist-Desktop-*.zip" set "ST_ZIP=Ready"
set "ST_PLUG=None "
if exist "bin\plugins\*\*.dll" set "ST_PLUG=Ready"

echo.
echo.
echo.
echo.
echo %PAD%╔══════════════════════════════════════════════════════════════════════╗
echo %PAD%║                                                                      ║
echo %PAD%║                          METROLIST DESKTOP                           ║
echo %PAD%║              Build ^& Release Manager  ^|  zerocritdamage              ║
echo %PAD%║                                                                      ║
echo %PAD%╠══════════════════════════════════════════════════════════════════════╣
echo %PAD%║   PROD: !ST_PROD!  ^|  DEV: !ST_DEV!  ^|  ZIP: !ST_ZIP!  ^|  Plugins: !ST_PLUG!    ║
echo %PAD%╟──────────────────────────────────────────────────────────────────────╢
echo %PAD%║                                                                      ║
echo %PAD%║   [1]  Production    bin\Metrolist.exe      Clean release (no debug) ║
echo %PAD%║   [2]  Development   bin\Metrolist-Dev.exe  Debug suite ^& profiler   ║
echo %PAD%║   [3]  Both          PROD + DEV             Side-by-side testing     ║
echo %PAD%║   [4]  Verify        Release Audit          Clean Audit ^& Handles    ║
echo %PAD%║   [5]  Package       dist\ Portable ZIP     PROD ZIP + SHA256SUMS    ║
echo %PAD%║   [6]  Test          Core Logic Tests       Parsers, Security ^& UI   ║
echo %PAD%║   [7]  Plugins       bin\plugins\           Compile plugins only     ║
echo %PAD%║                                                                      ║
echo %PAD%╟──────────────────────────────────────────────────────────────────────╢
echo %PAD%║   [Q]  Quit          Exit build manager                              ║
echo %PAD%╚══════════════════════════════════════════════════════════════════════╝
echo.
echo %PAD%  Status : !LAST_MSG!
echo.
<nul set /p="!BS!%PAD%  > Select action [1/2/3/4/5/6/7/Q]: "
choice /c 1234567Q /n >nul 2>nul
set "CH=%ERRORLEVEL%"

if "%CH%"=="8" (
    cls
    exit /b 0
)
if "%CH%"=="255" exit /b 0
if "%CH%"=="0" exit /b 0

set "MODE="
set "ACT_LBL="
if "%CH%"=="1" (
    set "MODE=PROD"
    set "ACT_LBL=[1] Production"
)
if "%CH%"=="2" (
    set "MODE=DEV"
    set "ACT_LBL=[2] Development"
)
if "%CH%"=="3" (
    set "MODE=BOTH"
    set "ACT_LBL=[3] Both (PROD + DEV)"
)
if "%CH%"=="4" (
    set "MODE=VERIFY"
    set "ACT_LBL=[4] Verify Release"
)
if "%CH%"=="5" (
    set "MODE=PACKAGE"
    set "ACT_LBL=[5] Package Release ZIP"
)
if "%CH%"=="6" (
    set "MODE=TEST"
    set "ACT_LBL=[6] Core Logic Tests"
)
if "%CH%"=="7" (
    set "MODE=PLUGINS"
    set "PLUGIN_FILTER="
    set "ACT_LBL=[7] Plugins (Compile Only)"
)

if "%MODE%"=="" goto menu_loop

cls
echo.
echo %PAD%========================================================================
echo %PAD%  Running !ACT_LBL!...
echo %PAD%========================================================================
call :exec_mode
set "RC=%ERRORLEVEL%"
if "%RC%"=="0" (
    set "LAST_MSG=!ACT_LBL! completed successfully."
) else (
    set "LAST_MSG=!ACT_LBL! failed with exit code !RC!."
)
echo.
echo %PAD%------------------------------------------------------------------------
echo %PAD%  !LAST_MSG!
echo %PAD%  Press any key to return to the menu...
pause >nul
goto menu_loop

:cli_run
call :exec_mode
set "RC=%ERRORLEVEL%"
if "%NOPAUSE%"=="0" pause
exit /b %RC%

:exec_mode
if /i "%MODE%"=="VERIFY" goto run_verify
if /i "%MODE%"=="PACKAGE" goto run_package
if /i "%MODE%"=="TEST" goto run_test

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo Could not find csc.exe. Enable .NET Framework 4.x in Windows Features.
    exit /b 1
)

if /i "%MODE%"=="PLUGINS" (
    if exist "bin\Metrolist.exe" (
        call :build_plugins "bin\Metrolist.exe"
    ) else if exist "bin\Metrolist-Dev.exe" (
        call :build_plugins "bin\Metrolist-Dev.exe"
    ) else (
        echo Build PROD or DEV first so plugins can reference the host API.
        exit /b 1
    )
    if errorlevel 1 goto build_fail
    exit /b 0
)

if not exist bin mkdir bin
set DATA_ROOT=%APPDATA%\Metrolist
if not exist "%DATA_ROOT%" mkdir "%DATA_ROOT%"

rem Keep bin\ clean with only portable .exe files; place mpv-2.dll & data\ in shared AppData root
if exist "bin\mpv-2.dll" del /f /q "bin\mpv-2.dll" >nul 2>nul
if exist "bin\data" rmdir /s /q "bin\data" >nul 2>nul
if exist "lib\mpv-2.dll" copy /y "lib\mpv-2.dll" "%DATA_ROOT%\mpv-2.dll" >nul 2>nul
if not exist "%DATA_ROOT%\data" mkdir "%DATA_ROOT%\data"
if exist "data\*" xcopy /y /q data\* "%DATA_ROOT%\data\" >nul 2>nul

if /i "%MODE%"=="PROD" (
    call :build_target "Production (Clean)" "bin\Metrolist.exe" 0
    if errorlevel 1 goto build_fail
    call :build_plugins "bin\Metrolist.exe"
    if errorlevel 1 goto build_fail
) else if /i "%MODE%"=="DEV" (
    call :build_target "Development (Debug + Profiler)" "bin\Metrolist-Dev.exe" 1
    if errorlevel 1 goto build_fail
    call :build_plugins "bin\Metrolist-Dev.exe"
    if errorlevel 1 goto build_fail
) else if /i "%MODE%"=="BOTH" (
    call :build_target "Production (Clean)" "bin\Metrolist.exe" 0
    if errorlevel 1 goto build_fail
    call :build_target "Development (Debug + Profiler)" "bin\Metrolist-Dev.exe" 1
    if errorlevel 1 goto build_fail
    call :build_plugins "bin\Metrolist.exe"
    if errorlevel 1 goto build_fail
)

echo.
echo Build complete ^(Mode: %MODE%^).
echo Shared runtime ^(mpv-2.dll ^& data\^): %DATA_ROOT%
if /i "%MODE%"=="BOTH" echo Side-by-side profiles: %APPDATA%\Metrolist ^(PROD^) and %APPDATA%\Metrolist-Dev ^(DEV^)
exit /b 0

:build_fail
echo.
echo Build failed!
exit /b 1

:run_verify
if not exist "%~dp0scripts\verify-release.ps1" (
    echo Missing verification script: scripts\verify-release.ps1
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\verify-release.ps1"
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
    echo.
    echo Verification failed - build Both first if bin\ binaries are missing.
    exit /b %RC%
)
echo.
echo Verification complete.
exit /b 0

:run_package
if not exist "%~dp0scripts\package-release.ps1" (
    echo Missing packaging script: scripts\package-release.ps1
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\package-release.ps1"
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
    echo.
    echo Packaging failed!
    exit /b %RC%
)
echo.
echo Package complete.
exit /b 0

:run_test
if not exist "%~dp0scripts\run-tests.ps1" (
    echo Missing test script: scripts\run-tests.ps1
    exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\run-tests.ps1"
set "RC=%ERRORLEVEL%"
if not "%RC%"=="0" (
    echo.
    echo Core logic tests failed - build PROD first if bin\Metrolist.exe is missing.
    exit /b %RC%
)
echo.
echo Core logic tests complete.
exit /b 0

:build_target
set "LBL=%~1"
set "OUT_EXE=%~2"
set "IS_DEV=%~3"
set "RSP=%TEMP%\metrolist_src_%RANDOM%_%RANDOM%.rsp"

echo.
echo Compiling [%LBL%] -^> %OUT_EXE%...
> "%RSP%" (
    echo /nologo
    echo /codepage:65001
    echo /target:winexe
    echo /platform:x64
    echo /optimize+
    echo /highentropyva+
    echo /filealign:512
    echo /win32icon:app.ico
    if exist "app.manifest" echo /win32manifest:app.manifest
    echo "/out:%OUT_EXE%"
    echo /reference:System.Windows.Forms.dll
    echo /reference:System.Drawing.dll
    echo /reference:System.Xml.dll
    echo /reference:System.Web.Extensions.dll
    echo /reference:System.Core.dll
    echo /reference:System.IO.Compression.dll
    echo /reference:System.IO.Compression.FileSystem.dll
    echo /reference:System.Net.Http.dll
    echo /reference:System.Security.dll
    if "%IS_DEV%"=="1" echo /define:METROLIST_DEV
)

if "%IS_DEV%"=="1" (
    for /f "delims=" %%F in ('dir /s /b src\*.cs') do (
        >> "%RSP%" echo "%%F"
    )
) else (
    for /f "delims=" %%F in ('dir /s /b src\*.cs') do (
        set "FP=%%F"
        if "!FP:\src\Debug\=!"=="!FP!" (
            >> "%RSP%" echo "%%F"
        )
    )
)

"%CSC%" @"%RSP%"
set "RC=%ERRORLEVEL%"
if exist "%RSP%" del /f /q "%RSP%" >nul
if not "%RC%"=="0" exit /b %RC%

call :sign_target "%OUT_EXE%"
echo Ready: %OUT_EXE%
exit /b 0

:build_plugins
set "HOST_EXE=%~1"
if not exist "plugins" exit /b 0
if not "%PLUGIN_FILTER%"=="" (
    if not exist "plugins\%PLUGIN_FILTER%\plugin.json" (
        echo Plugin not found: plugins\%PLUGIN_FILTER%\plugin.json
        exit /b 1
    )
    call :build_one_plugin "plugins\%PLUGIN_FILTER%" "%HOST_EXE%"
    if errorlevel 1 exit /b 1
    exit /b 0
)
for /d %%D in ("plugins\*") do (
    if exist "%%D\plugin.json" (
        call :build_one_plugin "%%D" "%HOST_EXE%"
        if errorlevel 1 exit /b 1
    )
)
exit /b 0

:build_one_plugin
set "PDIR=%~1"
set "PHOST=%~2"
set "PNAME=%~nx1"
set "PENTRY="
for /f "usebackq delims=" %%E in (`powershell.exe -NoProfile -Command "$m = Get-Content -LiteralPath '%PDIR%\plugin.json' -Raw | ConvertFrom-Json; Write-Output $m.entryAssembly"`) do set "PENTRY=%%E"
if "!PENTRY!"=="" set "PENTRY=!PNAME!.dll"
set "POUTDIR=bin\plugins\!PNAME!"
if not exist "!POUTDIR!" mkdir "!POUTDIR!"
echo.
echo Compiling Plugin [!PNAME!] -^> !POUTDIR!\!PENTRY!...
set "PRSP=%TEMP%\metrolist_plugin_%RANDOM%_%RANDOM%.rsp"
> "!PRSP!" (
    echo /nologo
    echo /codepage:65001
    echo /target:library
    echo /platform:x64
    echo /optimize+
    echo "/out:!POUTDIR!\!PENTRY!"
    echo "/reference:!PHOST!"
    echo /reference:System.Drawing.dll
    echo /reference:System.Web.Extensions.dll
    echo /reference:System.Core.dll
)
for /f "delims=" %%F in ('dir /s /b "!PDIR!\*.cs"') do (
    >> "!PRSP!" echo "%%F"
)
"%CSC%" @"!PRSP!"
set "PRC=%ERRORLEVEL%"
if exist "!PRSP!" del /f /q "!PRSP!" >nul
if not "!PRC!"=="0" exit /b !PRC!
copy /y "!PDIR!\plugin.json" "!POUTDIR!\plugin.json" >nul
echo Ready: !POUTDIR!\!PENTRY!
exit /b 0

:sign_target
set "SIGN_FILE=%~1"
if defined METROLIST_SIGN_PFX (
    if exist "%METROLIST_SIGN_PFX%" (
        where signtool >nul 2>nul
        if not errorlevel 1 (
            echo Signing %SIGN_FILE%...
            if defined METROLIST_SIGN_PASS (
                signtool sign /fd SHA256 /f "%METROLIST_SIGN_PFX%" /p "%METROLIST_SIGN_PASS%" /tr http://timestamp.digicert.com /td sha256 "%SIGN_FILE%" >nul
            ) else (
                signtool sign /fd SHA256 /f "%METROLIST_SIGN_PFX%" /tr http://timestamp.digicert.com /td sha256 "%SIGN_FILE%" >nul
            )
        )
    )
)
exit /b 0
