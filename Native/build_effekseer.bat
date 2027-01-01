@echo off
rem Downloads (first time only) and builds the Effekseer runtime that EffekseerBridge links against.
rem Needs: git, Python with "pip install --user cmake ninja", and the Visual Studio C++ build tools (2019 or later).
setlocal
set HERE=%~dp0
set EFK=%HERE%External\Effekseer
set EFK_TAG=1808

call "%HERE%vcvars.bat" || exit /b 1

if not exist "%EFK%\CMakeLists.txt" (
    git clone --depth 1 --branch %EFK_TAG% --recurse-submodules --shallow-submodules https://github.com/effekseer/Effekseer.git "%EFK%" || exit /b 1
)

rem Effekseer leaves some of a part's values unset when the effect's file doesn't name them, and then draws with whatever was
rem in that memory before: now and then a part of an effect didn't show. Its parts start out as zeros here
python "%HERE%patch_effekseer.py" "%EFK%" || exit /b 1

python -m cmake -S "%EFK%" -B "%EFK%\build" -G Ninja -DCMAKE_BUILD_TYPE=Release ^
    -DBUILD_EXAMPLES=OFF -DBUILD_TOOLS=OFF -DBUILD_GL=OFF -DBUILD_DX9=OFF -DBUILD_DX12=OFF -DBUILD_DX11=ON ^
    -DNETWORK_ENABLED=OFF -DUSE_MSVC_RUNTIME_LIBRARY_DLL=OFF || exit /b 1
python -m ninja -C "%EFK%\build" Effekseer EffekseerRendererCommon EffekseerRendererDX11 || exit /b 1
