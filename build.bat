@echo off
setlocal
cd /d "%~dp0"

rem ============================================================================
rem  Metrolist - Standalone Windows Build Script
rem  Uses built-in Windows .NET Framework C# compiler (csc.exe) + mpv-2.dll
rem ============================================================================
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo Could not find csc.exe. Enable .NET Framework 4.x in Windows Features.
    if not "%1"=="--nopause" pause
    exit /b 1
)

if not exist bin mkdir bin
set DATA_ROOT=%APPDATA%\Metrolist
if not exist "%DATA_ROOT%" mkdir "%DATA_ROOT%"

rem Keep bin\ clean with only Metrolist.exe; place mpv-2.dll & data\ in AppData root alongside settings
if exist "bin\mpv-2.dll" del /f /q "bin\mpv-2.dll" >nul
if exist "bin\data" rmdir /s /q "bin\data" >nul
if exist "lib\mpv-2.dll" copy /y "lib\mpv-2.dll" "%DATA_ROOT%\mpv-2.dll" >nul

echo Compiling Metrolist with %CSC%...
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /win32icon:app.ico /out:bin\Metrolist.exe ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xml.dll ^
  /reference:System.Web.Extensions.dll /reference:Microsoft.CSharp.dll /reference:System.Core.dll ^
  /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Net.Http.dll ^
  /recurse:src\*.cs

if errorlevel 1 (
    echo.
    echo Build failed!
    if not "%1"=="--nopause" pause
    exit /b 1
)

rem Copy dictionary and license data files to %APPDATA%\Metrolist\data
if not exist "%DATA_ROOT%\data" mkdir "%DATA_ROOT%\data"
if exist "data\*" xcopy /y /q data\* "%DATA_ROOT%\data\" >nul

echo.
echo Done: bin\Metrolist.exe
echo Runtime mpv-2.dll ^& data\ installed to %DATA_ROOT% (portable single-exe bin\).
if not "%1"=="--nopause" pause