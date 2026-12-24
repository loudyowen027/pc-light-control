@echo off
rem Builds PCLightControl.exe with the C# compiler that ships with Windows. Nothing to install.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
cd /d "%~dp0"
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:src\app.ico /win32manifest:src\app.manifest /out:PCLightControl.exe src\*.cs || exit /b 1
if "%1"=="test" (
  "%CSC%" /nologo /target:exe /main:T /win32manifest:src\app.manifest /out:tests\Tests.exe tests\Tests.cs src\*.cs || exit /b 1
  tests\Tests.exe tests\out tests\settings.txt || exit /b 1
)
