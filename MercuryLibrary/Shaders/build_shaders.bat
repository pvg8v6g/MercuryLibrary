@echo off
rem Compiles the library's shaders into the .bin files it embeds. Run it after changing a .hlsl file.
setlocal
set KIT=C:\Program Files (x86)\Windows Kits\10
set VER=10.0.19041.0
set FXC="%KIT%\bin\%VER%\x64\fxc.exe"
set INC="%KIT%\Include\%VER%\um"
cd /d "%~dp0"

%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo Water.bin Water.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo Waterfall.bin Waterfall.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo HeldWater.bin HeldWater.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo WetPicture.bin WetPicture.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo Occlusion.bin Occlusion.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo PointLight.bin PointLight.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo SunShadow.bin SunShadow.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E main /D D2D_FULL_SHADER /D D2D_ENTRY=main /I %INC% /Fo ShadowOcclusion.bin ShadowOcclusion.hlsl || exit /b 1
%FXC% /nologo /T vs_4_0 /O3 /E vertex /Fo TerrainVertex.bin Terrain.hlsl || exit /b 1
%FXC% /nologo /T ps_4_0 /O3 /E pixel /Fo TerrainPixel.bin Terrain.hlsl || exit /b 1

rem the 3D scene: one file each for the models and the land, built once for every shader in it
for %%S in (BodyVertex BodySunVertex BodyLineVertex BodyHiddenVertex BodyHiddenLineVertex BodyHiddenEdgeVertex PropVertex PropSunVertex PropLineVertex) do (
    %FXC% /nologo /T vs_5_0 /O3 /E %%S /Fo Scene%%S.bin SceneModel.hlsl || exit /b 1
)
for %%S in (ModelPixel ModelSunPixel LinePixel HiddenLinePixel HiddenEdgePixel) do (
    %FXC% /nologo /T ps_5_0 /O3 /E %%S /Fo Scene%%S.bin SceneModel.hlsl || exit /b 1
)
for %%S in (LandVertex LandSunVertex) do (
    %FXC% /nologo /T vs_5_0 /O3 /E %%S /Fo Scene%%S.bin SceneLand.hlsl || exit /b 1
)
%FXC% /nologo /T ps_5_0 /O3 /E LandPixel /Fo SceneLandPixel.bin SceneLand.hlsl || exit /b 1
%FXC% /nologo /T vs_5_0 /O3 /E CoverVertex /Fo SceneCoverVertex.bin SceneScreen.hlsl || exit /b 1
%FXC% /nologo /T ps_5_0 /O3 /E DepthPixel /Fo SceneDepthPixel.bin SceneScreen.hlsl || exit /b 1
%FXC% /nologo /T vs_5_0 /O3 /E WaterVertex /Fo SceneWaterVertex.bin SceneWater.hlsl || exit /b 1
for %%S in (WaterPixel WetPixel) do (
    %FXC% /nologo /T ps_5_0 /O3 /E %%S /Fo Scene%%S.bin SceneWater.hlsl || exit /b 1
)
%FXC% /nologo /T vs_5_0 /O3 /E WaterfallVertex /Fo SceneWaterfallVertex.bin SceneWaterfall.hlsl || exit /b 1
%FXC% /nologo /T ps_5_0 /O3 /E WaterfallPixel /Fo SceneWaterfallPixel.bin SceneWaterfall.hlsl || exit /b 1
%FXC% /nologo /T vs_5_0 /O3 /E CardVertex /Fo SceneCardVertex.bin SceneCard.hlsl || exit /b 1
for %%S in (CardPixel OverPixel ContactPixel) do (
    %FXC% /nologo /T ps_5_0 /O3 /E %%S /Fo Scene%%S.bin SceneCard.hlsl || exit /b 1
)
for %%S in (EdgePixel LightPixel LightSamplePixel) do (
    %FXC% /nologo /T ps_5_0 /O3 /E %%S /Fo Scene%%S.bin SceneLight.hlsl || exit /b 1
)
echo Shaders built.
