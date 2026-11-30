// Offline test: plays an .efkefc effect with the DX11 renderer and writes every frame to a BMP.
// It lays the effect out the way EffekseerBridge draws it, so the frames match what the game shows.
// usage: EffekseerTest.exe <effect.efkefc> <outDir> [width] [height] [maxFrames]

#include <d3d11.h>
#include <windows.h>
#include <cstdio>
#include <string>
#include <vector>

#include <Effekseer.h>
#include <EffekseerRendererDX11.h>

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "d3dcompiler.lib")

static void WriteBmp(const std::wstring& path, const uint8_t* rgba, int w, int h, int pitch)
{
	FILE* f = _wfopen(path.c_str(), L"wb");
	if (!f) return;
	BITMAPFILEHEADER fh{};
	BITMAPINFOHEADER ih{};
	ih.biSize = sizeof(ih);
	ih.biWidth = w;
	ih.biHeight = -h; // top-down
	ih.biPlanes = 1;
	ih.biBitCount = 32;
	ih.biCompression = BI_RGB;
	fh.bfType = 0x4D42;
	fh.bfOffBits = sizeof(fh) + sizeof(ih);
	fh.bfSize = fh.bfOffBits + w * h * 4;
	fwrite(&fh, sizeof(fh), 1, f);
	fwrite(&ih, sizeof(ih), 1, f);
	std::vector<uint8_t> row(w * 4);
	for (int y = 0; y < h; y++)
	{
		const uint8_t* src = rgba + y * pitch;
		for (int x = 0; x < w; x++)
		{
			row[x * 4 + 0] = src[x * 4 + 2];
			row[x * 4 + 1] = src[x * 4 + 1];
			row[x * 4 + 2] = src[x * 4 + 0];
			row[x * 4 + 3] = 255;
		}
		fwrite(row.data(), 1, row.size(), f);
	}
	fclose(f);
}

int wmain(int argc, wchar_t** argv)
{
	if (argc < 3)
	{
		wprintf(L"usage: EffekseerTest <effect.efkefc> <outDir> [width] [height] [maxFrames]\n");
		return 1;
	}
	std::wstring effectPath = argv[1];
	std::wstring outDir = argv[2];
	int width = argc > 3 ? _wtoi(argv[3]) : 816;
	int height = argc > 4 ? _wtoi(argv[4]) : 624;
	int maxFrames = argc > 5 ? _wtoi(argv[5]) : 600;

	ID3D11Device* device = nullptr;
	ID3D11DeviceContext* context = nullptr;
	D3D_FEATURE_LEVEL level;
	HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0,
								   D3D11_SDK_VERSION, &device, &level, &context);
	if (FAILED(hr))
	{
		wprintf(L"D3D11CreateDevice failed 0x%08x\n", hr);
		return 2;
	}

	// the scene target, and a copy of it that distortion effects read as their background
	auto makeTarget = [&](UINT bind, ID3D11Texture2D** tex) {
		D3D11_TEXTURE2D_DESC d{};
		d.Width = width;
		d.Height = height;
		d.MipLevels = 1;
		d.ArraySize = 1;
		d.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
		d.SampleDesc.Count = 1;
		d.Usage = D3D11_USAGE_DEFAULT;
		d.BindFlags = bind;
		device->CreateTexture2D(&d, nullptr, tex);
	};
	ID3D11Texture2D* sceneTex = nullptr;
	ID3D11Texture2D* backTex = nullptr;
	makeTarget(D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE, &sceneTex);
	makeTarget(D3D11_BIND_SHADER_RESOURCE, &backTex);
	ID3D11RenderTargetView* rtv = nullptr;
	device->CreateRenderTargetView(sceneTex, nullptr, &rtv);
	ID3D11ShaderResourceView* backSrv = nullptr;
	device->CreateShaderResourceView(backTex, nullptr, &backSrv);

	D3D11_TEXTURE2D_DESC sd{};
	sceneTex->GetDesc(&sd);
	sd.BindFlags = 0;
	sd.Usage = D3D11_USAGE_STAGING;
	sd.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
	ID3D11Texture2D* staging = nullptr;
	device->CreateTexture2D(&sd, nullptr, &staging);

	auto graphicsDevice = EffekseerRendererDX11::CreateGraphicsDevice(device, context);
	auto renderer = EffekseerRendererDX11::Renderer::Create(graphicsDevice, 40000);
	auto manager = Effekseer::Manager::Create(40000);
	manager->SetSpriteRenderer(renderer->CreateSpriteRenderer());
	manager->SetRibbonRenderer(renderer->CreateRibbonRenderer());
	manager->SetRingRenderer(renderer->CreateRingRenderer());
	manager->SetTrackRenderer(renderer->CreateTrackRenderer());
	manager->SetModelRenderer(renderer->CreateModelRenderer());
	manager->SetTextureLoader(renderer->CreateTextureLoader());
	manager->SetModelLoader(renderer->CreateModelLoader());
	manager->SetMaterialLoader(renderer->CreateMaterialLoader());
	manager->SetCurveLoader(Effekseer::MakeRefPtr<Effekseer::CurveLoader>());
	manager->SetCoordinateSystem(Effekseer::CoordinateSystem::RH);

	auto effect = Effekseer::Effect::Create(manager, (const char16_t*)effectPath.c_str());
	if (effect == nullptr)
	{
		wprintf(L"could not load %s\n", effectPath.c_str());
		return 3;
	}
	auto backgroundRef = EffekseerRendererDX11::CreateTexture(graphicsDevice, backSrv, nullptr, nullptr);
	static_cast<EffekseerRenderer::Renderer*>(renderer.Get())->SetBackground(backgroundRef);

	// the bridge's layout: a 4096 square viewport centred on the target,
	// projection [1,0,0,0 / 0,1,0,0 / 0,0,1,p / 0,0,0,1] with p = -(4096 / screenHeight), camera at z = -10
	const float viewportSize = 4096.0f;
	Effekseer::Matrix44 projection;
	projection.Indentity();
	// EFK_FLIP_Y=1 draws it upside down, to compare
	projection.Values[1][1] = _wgetenv(L"EFK_FLIP_Y") ? -1.0f : 1.0f;
	projection.Values[2][3] = -(viewportSize / (float)height);
	// the perspective is written for WebGL depth (-1..1); Direct3D clips outside 0..1, so remap z: z' = (z + w) / 2
	projection.Values[2][2] = (projection.Values[2][2] + projection.Values[2][3]) * 0.5f;
	projection.Values[3][2] = (projection.Values[3][2] + projection.Values[3][3]) * 0.5f;
	Effekseer::Matrix44 camera;
	camera.Indentity();
	camera.Values[3][2] = -10.0f;

	if (argc > 6 && wcscmp(argv[6], L"simple") == 0)
	{
		projection.PerspectiveFovRH(90.0f / 180.0f * 3.14f, (float)width / (float)height, 1.0f, 500.0f);
		camera.LookAtRH(Effekseer::Vector3D(10.0f, 5.0f, 20.0f), Effekseer::Vector3D(0, 0, 0), Effekseer::Vector3D(0, 1, 0));
	}
	auto handle = manager->Play(effect, 0, 0, 0);
	wprintf(L"handle %d\n", handle);

	int frame = 0;
	for (; frame < maxFrames; frame++)
	{
		Effekseer::Manager::UpdateParameter up;
		manager->Update(up);
		if (frame > 0 && !manager->Exists(handle)) break;
		if (frame % 20 == 0) wprintf(L"frame %d instances %d\n", frame, manager->GetTotalInstanceCount());

		const float clear[4] = {0.10f, 0.11f, 0.16f, 1.0f};
		context->ClearRenderTargetView(rtv, clear);
		context->CopyResource(backTex, sceneTex);
		context->OMSetRenderTargets(1, &rtv, nullptr);

		D3D11_VIEWPORT vp{};
		bool simple = argc > 6;
		vp.TopLeftX = simple ? 0 : width / 2.0f - viewportSize / 2.0f;
		vp.TopLeftY = simple ? 0 : height / 2.0f - viewportSize / 2.0f;
		vp.Width = simple ? (float)width : viewportSize;
		vp.Height = simple ? (float)height : viewportSize;
		vp.MaxDepth = 1.0f;
		context->RSSetViewports(1, &vp);

		renderer->SetTime(frame / 60.0f);
		renderer->SetProjectionMatrix(projection);
		renderer->SetCameraMatrix(camera);
		renderer->BeginRendering();
		Effekseer::Manager::DrawParameter dp;
		dp.ZNear = 0.0f;
		dp.ZFar = 1.0f;
		dp.ViewProjectionMatrix = renderer->GetCameraProjectionMatrix();
		manager->DrawHandle(handle, dp);
		renderer->EndRendering();

		context->CopyResource(staging, sceneTex);
		D3D11_MAPPED_SUBRESOURCE m{};
		if (SUCCEEDED(context->Map(staging, 0, D3D11_MAP_READ, 0, &m)))
		{
			wchar_t name[64];
			swprintf(name, 64, L"\\f%04d.bmp", frame);
			WriteBmp(outDir + name, (const uint8_t*)m.pData, width, height, (int)m.RowPitch);
			context->Unmap(staging, 0);
		}
	}
	wprintf(L"frames: %d\n", frame);
	return 0;
}
