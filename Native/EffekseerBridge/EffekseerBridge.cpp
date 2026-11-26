// EffekseerBridge: a small C API over the Effekseer runtime and its Direct3D 11 renderer, for MercuryLibrary.
// It draws effects onto a texture of the caller's own D3D11 device (Win2D's), laid out the way RPG Maker MZ does it,
// so effects made for MZ (Dreams Circle and others) look the same here.
//
// Every call runs on the caller's draw thread while it holds the device lock.

#include <d3d11.h>
#include <windows.h>
#include <map>

#include <Effekseer.h>
#include <EffekseerRendererDX11.h>

#define EFK_API extern "C" __declspec(dllexport)

namespace
{
// RPG Maker MZ draws each effect into a 4096 pixel square centred on its target (rmmz_sprites.js, Sprite_Animation)
constexpr float ViewportSize = 4096.0f;

struct Context
{
	ID3D11Device* device = nullptr;
	ID3D11DeviceContext* context = nullptr;
	Effekseer::Backend::GraphicsDeviceRef graphicsDevice;
	EffekseerRendererDX11::RendererRef renderer;
	Effekseer::ManagerRef manager;
	std::map<int, Effekseer::EffectRef> effects;
	int nextEffectId = 1;
	float time = 0.0f;

	// the frame being drawn
	ID3D11Texture2D* target = nullptr;
	ID3D11RenderTargetView* targetView = nullptr;
	int targetWidth = 0;
	int targetHeight = 0;

	// a copy of the scene under the effects, read by distortion effects
	ID3D11Texture2D* background = nullptr;
	ID3D11ShaderResourceView* backgroundView = nullptr;
	Effekseer::Backend::TextureRef backgroundRef;
	D3D11_TEXTURE2D_DESC backgroundDesc{};

	// the caller's state, put back after drawing
	ID3D11RenderTargetView* savedTargets[D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT]{};
	ID3D11DepthStencilView* savedDepth = nullptr;
	D3D11_VIEWPORT savedViewports[D3D11_VIEWPORT_AND_SCISSORRECT_OBJECT_COUNT_PER_PIPELINE]{};
	UINT savedViewportCount = 0;
};

template <typename T> void Release(T*& p)
{
	if (p)
	{
		p->Release();
		p = nullptr;
	}
}

void ReleaseBackground(Context* c)
{
	c->backgroundRef.Reset();
	Release(c->backgroundView);
	Release(c->background);
	c->backgroundDesc = {};
}

// makes sure the background copy matches the target's size and format
bool EnsureBackground(Context* c, const D3D11_TEXTURE2D_DESC& targetDesc)
{
	if (c->background && c->backgroundDesc.Width == targetDesc.Width && c->backgroundDesc.Height == targetDesc.Height &&
		c->backgroundDesc.Format == targetDesc.Format)
	{
		return true;
	}

	ReleaseBackground(c);
	D3D11_TEXTURE2D_DESC d{};
	d.Width = targetDesc.Width;
	d.Height = targetDesc.Height;
	d.MipLevels = 1;
	d.ArraySize = 1;
	d.Format = targetDesc.Format;
	d.SampleDesc.Count = 1;
	d.Usage = D3D11_USAGE_DEFAULT;
	d.BindFlags = D3D11_BIND_SHADER_RESOURCE;
	if (FAILED(c->device->CreateTexture2D(&d, nullptr, &c->background))) return false;
	if (FAILED(c->device->CreateShaderResourceView(c->background, nullptr, &c->backgroundView))) return false;
	c->backgroundRef = EffekseerRendererDX11::CreateTexture(c->graphicsDevice, c->backgroundView, nullptr, nullptr);
	c->backgroundDesc = d;
	return true;
}
} // namespace

// d3dDevice is an ID3D11Device*. Returns null when the renderer can't be made
EFK_API void* efk_create(void* d3dDevice, int maxInstances, int maxSquares)
{
	if (!d3dDevice) return nullptr;
	auto c = new Context();
	c->device = static_cast<ID3D11Device*>(d3dDevice);
	c->device->AddRef();
	c->device->GetImmediateContext(&c->context);

	c->graphicsDevice = EffekseerRendererDX11::CreateGraphicsDevice(c->device, c->context);
	c->renderer = EffekseerRendererDX11::Renderer::Create(c->graphicsDevice, maxSquares);
	if (c->renderer == nullptr)
	{
		Release(c->context);
		Release(c->device);
		delete c;
		return nullptr;
	}

	c->manager = Effekseer::Manager::Create(maxInstances);
	c->manager->SetSpriteRenderer(c->renderer->CreateSpriteRenderer());
	c->manager->SetRibbonRenderer(c->renderer->CreateRibbonRenderer());
	c->manager->SetRingRenderer(c->renderer->CreateRingRenderer());
	c->manager->SetTrackRenderer(c->renderer->CreateTrackRenderer());
	c->manager->SetModelRenderer(c->renderer->CreateModelRenderer());
	c->manager->SetTextureLoader(c->renderer->CreateTextureLoader());
	c->manager->SetModelLoader(c->renderer->CreateModelLoader());
	c->manager->SetMaterialLoader(c->renderer->CreateMaterialLoader());
	c->manager->SetCurveLoader(Effekseer::MakeRefPtr<Effekseer::CurveLoader>());
	c->manager->SetCoordinateSystem(Effekseer::CoordinateSystem::RH);
	return c;
}

EFK_API void efk_destroy(void* ctx)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return;
	c->manager->StopAllEffects();
	c->effects.clear();
	ReleaseBackground(c);
	Release(c->targetView);
	c->manager.Reset();
	c->renderer.Reset();
	c->graphicsDevice.Reset();
	Release(c->context);
	Release(c->device);
	delete c;
}

// loads an .efkefc (its textures, models and materials are found next to it). Returns an id, or 0 when it fails
EFK_API int efk_load(void* ctx, const wchar_t* path)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || !path) return 0;
	auto effect = Effekseer::Effect::Create(c->manager, reinterpret_cast<const char16_t*>(path));
	if (effect == nullptr) return 0;
	int id = c->nextEffectId++;
	c->effects[id] = effect;
	return id;
}

EFK_API void efk_unload(void* ctx, int effectId)
{
	auto c = static_cast<Context*>(ctx);
	if (c) c->effects.erase(effectId);
}

// how many frames (at 60 a second) the effect lasts at most. Effects that loop forever give a very large number
EFK_API int efk_length(void* ctx, int effectId)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return 0;
	auto it = c->effects.find(effectId);
	if (it == c->effects.end()) return 0;
	return it->second->CalculateTerm().TermMax;
}

// starts the effect. Returns its handle, or -1
EFK_API int efk_play(void* ctx, int effectId)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return -1;
	auto it = c->effects.find(effectId);
	if (it == c->effects.end()) return -1;
	return c->manager->Play(it->second, 0.0f, 0.0f, 0.0f);
}

EFK_API void efk_stop(void* ctx, int handle)
{
	auto c = static_cast<Context*>(ctx);
	if (c) c->manager->StopEffect(handle);
}

EFK_API void efk_stop_all(void* ctx)
{
	auto c = static_cast<Context*>(ctx);
	if (c) c->manager->StopAllEffects();
}

EFK_API int efk_exists(void* ctx, int handle)
{
	auto c = static_cast<Context*>(ctx);
	return c && c->manager->Exists(handle) ? 1 : 0;
}

// rotation in degrees, scale 1 is the effect's own size, the way MZ's animation settings give them
EFK_API void efk_set_transform(void* ctx, int handle, float rotateX, float rotateY, float rotateZ, float scale)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return;
	const float r = 3.14159265f / 180.0f;
	c->manager->SetLocation(handle, 0.0f, 0.0f, 0.0f);
	c->manager->SetRotation(handle, rotateX * r, rotateY * r, rotateZ * r);
	c->manager->SetScale(handle, scale, scale, scale);
}

// 1 is normal speed
EFK_API void efk_set_speed(void* ctx, int handle, float speed)
{
	auto c = static_cast<Context*>(ctx);
	if (c) c->manager->SetSpeed(handle, speed);
}

EFK_API void efk_set_paused(void* ctx, int handle, int paused)
{
	auto c = static_cast<Context*>(ctx);
	if (c) c->manager->SetPaused(handle, paused != 0);
}

// moves every effect on by this many frames (60 a second)
EFK_API void efk_update(void* ctx, float frames)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || frames <= 0.0f) return;
	Effekseer::Manager::UpdateParameter p;
	p.DeltaFrame = frames;
	c->manager->Update(p);
	c->time += frames / 60.0f;
}

EFK_API int efk_instance_count(void* ctx)
{
	auto c = static_cast<Context*>(ctx);
	return c ? c->manager->GetTotalInstanceCount() : 0;
}

// starts drawing onto texture (an ID3D11Texture2D* that can be a render target). The picture already on it becomes
// the background distortion effects bend. Returns 0 when the texture can't be drawn on
EFK_API int efk_begin(void* ctx, void* texture)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || !texture) return 0;

	c->target = static_cast<ID3D11Texture2D*>(texture);
	D3D11_TEXTURE2D_DESC desc{};
	c->target->GetDesc(&desc);
	if (!(desc.BindFlags & D3D11_BIND_RENDER_TARGET)) return 0;
	if (FAILED(c->device->CreateRenderTargetView(c->target, nullptr, &c->targetView))) return 0;
	c->targetWidth = (int)desc.Width;
	c->targetHeight = (int)desc.Height;

	c->context->OMGetRenderTargets(D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT, c->savedTargets, &c->savedDepth);
	c->savedViewportCount = D3D11_VIEWPORT_AND_SCISSORRECT_OBJECT_COUNT_PER_PIPELINE;
	c->context->RSGetViewports(&c->savedViewportCount, c->savedViewports);

	if (EnsureBackground(c, desc))
	{
		c->context->CopyResource(c->background, c->target);
		static_cast<EffekseerRenderer::Renderer*>(c->renderer.Get())->SetBackground(c->backgroundRef);
	}

	c->context->OMSetRenderTargets(1, &c->targetView, nullptr);
	return 1;
}

// draws one effect centred on x, y (pixels on the texture). referenceHeight is the screen height the effect is sized
// for, as MZ sizes effects by the screen's height: give the texture's height to get MZ's look
EFK_API void efk_draw(void* ctx, int handle, float x, float y, int mirror, float referenceHeight)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || !c->targetView || !c->manager->Exists(handle)) return;
	if (referenceHeight <= 0.0f) referenceHeight = (float)c->targetHeight;

	D3D11_VIEWPORT vp{};
	vp.TopLeftX = x - ViewportSize / 2.0f;
	vp.TopLeftY = y - ViewportSize / 2.0f;
	vp.Width = ViewportSize;
	vp.Height = ViewportSize;
	vp.MinDepth = 0.0f;
	vp.MaxDepth = 1.0f;
	c->context->RSSetViewports(1, &vp);

	// MZ's projection [x,0,0,0 / 0,-1,0,0 / 0,0,1,p / 0,0,0,1] with p = -(4096 / height), and its camera at z -10.
	// MZ's numbers are for WebGL depth (-1..1); Direct3D keeps only 0..1, so z is remapped to (z + w) / 2
	Effekseer::Matrix44 projection;
	projection.Indentity();
	projection.Values[0][0] = mirror ? -1.0f : 1.0f;
	projection.Values[1][1] = -1.0f;
	projection.Values[2][3] = -(ViewportSize / referenceHeight);
	projection.Values[2][2] = (1.0f + projection.Values[2][3]) * 0.5f;
	projection.Values[3][2] = 0.5f;

	Effekseer::Matrix44 camera;
	camera.Indentity();
	camera.Values[3][2] = -10.0f;

	c->renderer->SetTime(c->time);
	c->renderer->SetProjectionMatrix(projection);
	c->renderer->SetCameraMatrix(camera);
	c->renderer->BeginRendering();
	Effekseer::Manager::DrawParameter dp;
	dp.ZNear = 0.0f;
	dp.ZFar = 1.0f;
	dp.ViewProjectionMatrix = c->renderer->GetCameraProjectionMatrix();
	c->manager->DrawHandle(handle, dp);
	c->renderer->EndRendering();
}

// finishes drawing and puts the caller's render targets and viewports back
EFK_API void efk_end(void* ctx)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return;

	c->context->OMSetRenderTargets(D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT, c->savedTargets, c->savedDepth);
	for (auto& t : c->savedTargets) Release(t);
	Release(c->savedDepth);
	c->context->RSSetViewports(c->savedViewportCount, c->savedViewports);

	Release(c->targetView);
	c->target = nullptr;
}
