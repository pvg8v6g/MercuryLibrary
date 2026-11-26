@echo off
rem The C runtime is linked in (/MT) so players need no Visual C++ redistributable.
rem Builds EffekseerBridge.dll into MercuryLibrary\Native (packed into the NuGet package from there)
rem and the EffekseerTest frame renderer. Run build_effekseer.bat once first.
setlocal
set HERE=%~dp0
set EFK=%HERE%External\Effekseer
set LIBS=%EFK%\build\Dev\Cpp
set OUT=%HERE%..\MercuryLibrary\Native

if not exist "%LIBS%\EffekseerRendererDX11\EffekseerRendererDX11.lib" (
    echo Effekseer is not built yet: run build_effekseer.bat first.
    exit /b 1
)

call "%HERE%vcvars.bat" || exit /b 1
if not exist "%OUT%" mkdir "%OUT%"

set INCLUDES=/I"%EFK%\Dev\Cpp\Effekseer" /I"%EFK%\Dev\Cpp\EffekseerRendererDX11" /I"%EFK%\Dev\Cpp\EffekseerRendererCommon" /I"%EFK%\Dev\Cpp"
set EFKLIBS="%LIBS%\Effekseer\Effekseer.lib" "%LIBS%\EffekseerRendererCommon\EffekseerRendererCommon.lib" "%LIBS%\EffekseerRendererDX11\EffekseerRendererDX11.lib" d3d11.lib d3dcompiler.lib dxgi.lib

pushd "%HERE%EffekseerBridge"
cl /nologo /std:c++17 /EHsc /O2 /MT /utf-8 /LD /DUNICODE /D_UNICODE %INCLUDES% EffekseerBridge.cpp /Fe:"%OUT%\EffekseerBridge.dll" /link %EFKLIBS% || (popd & exit /b 1)
del /q "%OUT%\EffekseerBridge.exp" "%OUT%\EffekseerBridge.lib" 2>nul
popd

pushd "%HERE%EffekseerTest"
cl /nologo /std:c++17 /EHsc /O2 /MT /utf-8 /DUNICODE /D_UNICODE %INCLUDES% main.cpp /Fe:EffekseerTest.exe /link %EFKLIBS% || (popd & exit /b 1)
popd
