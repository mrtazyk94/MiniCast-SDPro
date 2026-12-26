@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul
title MiniCast Studio
set "compiler=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%compiler%" set "compiler=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%compiler%" (
    echo Потрібен .NET Framework 4.x у Windows.
    goto fail
)
set "app=%~dp0Windows"
set "build=%TEMP%\MiniCastStudio-%RANDOM%-%RANDOM%"
mkdir "%build%" || goto fail
"%compiler%" /nologo /target:exe /optimize+ /codepage:65001 /reference:System.Web.Extensions.dll /reference:System.Drawing.dll /reference:System.Management.dll /out:"%build%\MiniCastStudio.exe" "%app%\Launcher.cs" "%app%\Stock.cs" "%app%\Metrics.cs" "%app%\GpuThermal.cs" "%app%\CoreTempReader.cs" "%app%\SsdTempReader.cs"
if errorlevel 1 goto fail
set "option="
if /i "%~1"=="--no-browser" set "option=--no-browser"
"%build%\MiniCastStudio.exe" "%~dp0web\index.html" %option%
if errorlevel 1 goto fail
exit /b 0
:fail
echo Перевірте, що архів повністю розпакований.
if /i not "%~1"=="--no-browser" pause
exit /b 1
