@echo off
rem Finds the newest Visual Studio with the C++ tools and sets up its x64 compiler.
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set VSDIR=
for /f "delims=" %%i in ('call "%VSWHERE%" -all -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath') do set "VSDIR=%%i"
if not defined VSDIR (
    echo Visual Studio C++ build tools not found.
    exit /b 1
)
set "PATH=%PATH%;%ProgramFiles(x86)%\Microsoft Visual Studio\Installer;%APPDATA%\Python\Python313\Scripts"
call "%VSDIR%\VC\Auxiliary\Build\vcvars64.bat" >nul
