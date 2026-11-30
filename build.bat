@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
cd /d "%~dp0"
if not exist bin mkdir bin
set LOGIC=src\Classifier.cs src\DesktopScanner.cs src\LinkResolver.cs src\JsonFile.cs src\TodoStore.cs src\ConfigStore.cs
"%CSC%" /nologo /target:exe /out:bin\Tests.exe /r:System.Web.Extensions.dll %LOGIC% tests\Tests.cs
if errorlevel 1 exit /b 1
if "%1"=="test" goto test
if "%1"=="icon" goto icon
"%CSC%" /nologo /target:winexe /optimize+ /out:bin\DeskOrganizer.exe /win32icon:assets\app.ico /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
if errorlevel 1 exit /b 1
:: keep a copy in the repo root so downloaders can find it easily
copy /y bin\DeskOrganizer.exe DeskOrganizer.exe >nul
if errorlevel 1 echo Warning: root DeskOrganizer.exe is in use and was not updated
echo Build OK
exit /b 0
:test
bin\Tests.exe
exit /b %errorlevel%
:icon
"%CSC%" /nologo /target:exe /out:bin\MakeIcon.exe /r:System.Drawing.dll tools\MakeIcon.cs
if errorlevel 1 exit /b 1
bin\MakeIcon.exe assets
exit /b %errorlevel%
