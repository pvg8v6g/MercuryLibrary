// EffekseerBridge: a small C API over the Effekseer runtime and its Direct3D 11 renderer, for MercuryLibrary.
// It draws effects onto a texture of the caller's own D3D11 device (Win2D's), each centred on a point and sized by
// a screen height, the layout most Effekseer effect packs are made for.
//
// Every call runs on the caller's draw thread while it holds the device lock.

#include <d3d11.h>
#include <windows.h>
#include <share.h>
#include <algorithm>
#include <cmath>
#include <map>
#include <vector>

#include <Effekseer.h>
#include <Effekseer/Effekseer.DefaultFile.h>
#include <Effekseer/Effekseer.EffectNode.h>
#include <Effekseer/Effekseer.EffectNodeRing.h>
#include <Effekseer/Effekseer.EffectNodeSprite.h>
#include <EffekseerRendererDX11.h>

#define EFK_API extern "C" __declspec(dllexport)

namespace
{
// Effekseer opens its files for itself alone, so an editor and a game loading the same effect at the same moment would each
// lose some of its pictures without a word. This shares them, and waits a little for a program that doesn't
class SharedFiles : public Effekseer::DefaultFileInterface
{
public:
	Effekseer::FileReaderRef OpenRead(const char16_t* path) override
	{
		for (int i = 0; i < 20; i++)
		{
			if (auto file = _wfsopen(reinterpret_cast<const wchar_t*>(path), L"rb", _SH_DENYNO)) return Effekseer::MakeRefPtr<Effekseer::DefaultFileReader>(file);
			if (GetLastError() != ERROR_SHARING_VIOLATION) return nullptr;
			Sleep(5);
		}
		return nullptr;
	}
};

// each effect is drawn into a 4096 pixel square centred on its target
constexpr float ViewportSize = 4096.0f;

// a sprite this big or bigger is made to cover the whole screen (a dim or a full-screen flash): packs size those
// 100 to 200, while the biggest ordinary part in the packs tried was 90
constexpr float ScreenPartSize = 100.0f;

// how a draw treats the screen parts
constexpr int ScreenPartsAsMade = 0;
constexpr int ScreenPartsHidden = 1;
constexpr int ScreenPartsFullScreen = 2;

// an effect's drawn parts in the order the effect lists them (the numbers a draw hides them by), each marked as
// screen-wide or not, found when it loads. Drawing shows or hides them through each part's IsRendered flag, which is
// read as it draws and put back afterwards
struct Parts
{
	std::vector<Effekseer::EffectNodeImplemented*> all;
	std::vector<bool> isScreen;
	bool hasScreen = false;
	float smallestScreen = 0.0f; // the smallest screen part's size, for sizing them to fill the screen
};

// an effect loaded only to list its parts, with nothing to draw it
struct Inspection
{
	Effekseer::ManagerRef manager;
	Effekseer::EffectRef effect;
	Parts parts;
};

struct Context
{
	ID3D11Device* device = nullptr;
	ID3D11DeviceContext* context = nullptr;
	Effekseer::Backend::GraphicsDeviceRef graphicsDevice;
	EffekseerRendererDX11::RendererRef renderer;
	Effekseer::ManagerRef manager;
	std::map<int, Effekseer::EffectRef> effects;
	std::map<const Effekseer::Effect*, Parts> parts;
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

	// what stands in the scene by depth, for parts to fade out into. Only while a scene is drawn
	Effekseer::Backend::TextureRef sceneDepth;
	ID3D11ShaderResourceView* sceneDepthView = nullptr;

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

// the biggest size a part's scaling reaches (its larger side), or 0 when it's scaled some other way
float BiggestSize(const Effekseer::ScalingParameter& s)
{
	using T = Effekseer::ParameterScalingType;
	switch (s.ScalingType)
	{
	case T::ParameterScalingType_Fixed:
		return std::max(s.ScalingFixed.Position.X, s.ScalingFixed.Position.Y);
	case T::ParameterScalingType_PVA:
		return std::max(s.ScalingPVA.Position.max.x, s.ScalingPVA.Position.max.y);
	case T::ParameterScalingType_SinglePVA:
		return s.ScalingSinglePVA.Position.max;
	case T::ParameterScalingType_SingleEasing:
		return std::max({s.ScalingSingleEasing.start.max, s.ScalingSingleEasing.middle.max, s.ScalingSingleEasing.end.max});
	case T::ParameterScalingType_Easing:
		return std::max({s.ScalingEasing.start.max.x, s.ScalingEasing.start.max.y, s.ScalingEasing.end.max.x,
						 s.ScalingEasing.end.max.y});
	default:
		return 0.0f;
	}
}

// how big a part is drawn at most: a ring's outer edge across, anything else its scaling's biggest size
float PartSize(Effekseer::EffectNodeImplemented* part)
{
	if (part->GetType() != Effekseer::EffectNodeType::Ring) return BiggestSize(part->ScalingParam);

	auto& outer = static_cast<Effekseer::EffectNodeRing*>(part)->OuterLocation;
	float radius = 0.0f;
	if (outer.type == Effekseer::RingLocationParameter::Fixed) radius = outer.fixed.location.x;
	else if (outer.type == Effekseer::RingLocationParameter::PVA) radius = outer.pva.location.max.x;
	else radius = std::max(outer.easing.start.max.x, outer.easing.end.max.x);
	return radius * 2.0f;
}

// lists the drawn parts under node in order, marking the screen-wide sprites
void FindParts(Effekseer::EffectNode* node, Parts& parts)
{
	auto type = node->GetType();
	if (type != Effekseer::EffectNodeType::Root && type != Effekseer::EffectNodeType::NoneType)
	{
		auto part = static_cast<Effekseer::EffectNodeImplemented*>(node);
		if (part->IsRendered)
		{
			auto size = BiggestSize(part->ScalingParam);
			auto screen = type == Effekseer::EffectNodeType::Sprite && size >= ScreenPartSize;
			parts.all.push_back(part);
			parts.isScreen.push_back(screen);
			if (screen)
			{
				parts.hasScreen = true;
				parts.smallestScreen = parts.smallestScreen > 0.0f ? std::min(parts.smallestScreen, size) : size;
			}
		}
	}

	for (int i = 0; i < node->GetChildrenCount(); i++) FindParts(node->GetChild(i), parts);
}

// shows the parts this pass draws: the screen-wide ones, the rest, or both, never a hidden one
void ShowParts(Parts& parts, const std::vector<bool>& hidden, bool screen, bool other)
{
	for (size_t i = 0; i < parts.all.size(); i++)
	{
		parts.all[i]->IsRendered = !hidden[i] && (parts.isScreen[i] ? screen : other);
	}
}

bool TurnsToCamera(Effekseer::EffectNodeImplemented* part)
{
	using T = Effekseer::EffectNodeType;
	if (part->GetType() == T::Sprite) return static_cast<Effekseer::EffectNodeSprite*>(part)->Billboard != Effekseer::BillboardType::Fixed;
	if (part->GetType() == T::Ring) return static_cast<Effekseer::EffectNodeRing*>(part)->Billboard != Effekseer::BillboardType::Fixed;
	return false;
}

// fades a flat part out over this distance (in the effect's units) before what it cuts into, so there's no straight edge
// where it does. Only parts that turn to the camera, unless it's all of them: a circle on the ground is always that near.
// Those made with a fade of their own keep it. Returns what to hand to HardenParts afterwards
std::vector<Effekseer::EffectNodeImplemented*> SoftenParts(Parts& parts, float distance, bool all)
{
	std::vector<Effekseer::EffectNodeImplemented*> softened;
	for (auto part : parts.all)
	{
		auto type = part->GetType();
		auto& basic = part->RendererCommon.BasicParameter;
		if (basic.SoftParticleDistanceFar != 0.0f || basic.SoftParticleDistanceNear != 0.0f || basic.SoftParticleDistanceNearOffset != 0.0f) continue;
		if (!TurnsToCamera(part) && !(all && (type == Effekseer::EffectNodeType::Sprite || type == Effekseer::EffectNodeType::Ring))) continue;
		basic.SoftParticleDistanceFar = distance;
		softened.push_back(part);
	}
	return softened;
}

void HardenParts(const std::vector<Effekseer::EffectNodeImplemented*>& softened)
{
	for (auto part : softened) part->RendererCommon.BasicParameter.SoftParticleDistanceFar = 0.0f;
}

void ShowAllParts(Parts& parts)
{
	for (auto part : parts.all) part->IsRendered = true;
}

// one part's details, for a list to pick parts to hide from. kind: 2 sprite, 3 ribbon, 4 ring, 5 model, 6 track.
// texture gets its first texture's path (as the effect names it), cut to textureLength characters with the null
int PartInfo(Effekseer::Effect* effect, const Parts& parts, int index, int* kind, float* size, int* count,
			 int* screen, wchar_t* texture, int textureLength)
{
	if (index < 0 || index >= (int)parts.all.size()) return 0;

	auto part = parts.all[index];
	if (kind) *kind = (int)part->GetType();
	if (size) *size = PartSize(part);
	if (count) *count = part->CommonValues.MaxGeneration;
	if (screen) *screen = parts.isScreen[index] ? 1 : 0;
	if (texture && textureLength > 0)
	{
		texture[0] = 0;
		auto image = part->GetBasicRenderParameter().TextureIndexes[0];
		if (image >= 0 && image < effect->GetColorImageCount())
		{
			auto path = effect->GetColorImagePath(image);
			int i = 0;
			for (; path && path[i] && i < textureLength - 1; i++) texture[i] = (wchar_t)path[i];
			texture[i] = 0;
		}
	}
	return 1;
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

	auto files = Effekseer::MakeRefPtr<SharedFiles>();
	c->manager = Effekseer::Manager::Create(maxInstances);
	c->manager->SetSpriteRenderer(c->renderer->CreateSpriteRenderer());
	c->manager->SetRibbonRenderer(c->renderer->CreateRibbonRenderer());
	c->manager->SetRingRenderer(c->renderer->CreateRingRenderer());
	c->manager->SetTrackRenderer(c->renderer->CreateTrackRenderer());
	c->manager->SetModelRenderer(c->renderer->CreateModelRenderer());
	c->manager->SetTextureLoader(c->renderer->CreateTextureLoader(files));
	c->manager->SetModelLoader(c->renderer->CreateModelLoader(files));
	c->manager->SetMaterialLoader(c->renderer->CreateMaterialLoader(files));
	c->manager->SetCurveLoader(Effekseer::MakeRefPtr<Effekseer::CurveLoader>(files));
	c->manager->SetEffectLoader(Effekseer::Effect::CreateEffectLoader(files));
	c->manager->SetCoordinateSystem(Effekseer::CoordinateSystem::RH);
	return c;
}

EFK_API void efk_destroy(void* ctx)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return;
	c->manager->StopAllEffects();
	c->effects.clear();
	c->parts.clear();
	ReleaseBackground(c);
	c->sceneDepth.Reset();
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
	FindParts(effect->GetRoot(), c->parts[effect.Get()]);
	return id;
}

EFK_API void efk_unload(void* ctx, int effectId)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return;
	auto it = c->effects.find(effectId);
	if (it == c->effects.end()) return;
	c->parts.erase(it->second.Get());
	c->effects.erase(it);
}

// how many parts of the effect are made to cover the whole screen (dims and full-screen flashes)
EFK_API int efk_screen_part_count(void* ctx, int effectId)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return 0;
	auto it = c->effects.find(effectId);
	if (it == c->effects.end()) return 0;
	auto p = c->parts.find(it->second.Get());
	if (p == c->parts.end()) return 0;
	return (int)std::count(p->second.isScreen.begin(), p->second.isScreen.end(), true);
}

// how many drawn parts the effect has: the parts efk_draw hides by number, 0 to one less than this
EFK_API int efk_part_count(void* ctx, int effectId)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return 0;
	auto it = c->effects.find(effectId);
	if (it == c->effects.end()) return 0;
	auto p = c->parts.find(it->second.Get());
	return p == c->parts.end() ? 0 : (int)p->second.all.size();
}

// loads an .efkefc only to list its parts, with no device: no textures are loaded. Returns null when it fails.
// The parts are numbered the same as the loaded effect's
EFK_API void* efk_inspect_open(const wchar_t* path)
{
	if (!path) return nullptr;
	auto inspection = new Inspection();
	inspection->manager = Effekseer::Manager::Create(1);
	inspection->effect = Effekseer::Effect::Create(inspection->manager, reinterpret_cast<const char16_t*>(path));
	if (inspection->effect == nullptr)
	{
		delete inspection;
		return nullptr;
	}

	FindParts(inspection->effect->GetRoot(), inspection->parts);
	return inspection;
}

EFK_API int efk_inspect_part_count(void* inspection)
{
	return inspection ? (int)static_cast<Inspection*>(inspection)->parts.all.size() : 0;
}

// one part's details (see PartInfo). Returns 0 when there's no such part
EFK_API int efk_inspect_part(void* inspection, int index, int* kind, float* size, int* count, int* screen,
							 wchar_t* texture, int textureLength)
{
	if (!inspection) return 0;
	auto i = static_cast<Inspection*>(inspection);
	return PartInfo(i->effect.Get(), i->parts, index, kind, size, count, screen, texture, textureLength);
}

EFK_API void efk_inspect_close(void* inspection)
{
	auto i = static_cast<Inspection*>(inspection);
	if (!i) return;
	i->effect.Reset();
	i->manager.Reset();
	delete i;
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

// rotation in degrees, scale 1 is the effect's own size. Z turns it
// clockwise on the screen (Effekseer turns anticlockwise with up as up, so it's passed the other way)
EFK_API void efk_set_transform(void* ctx, int handle, float rotateX, float rotateY, float rotateZ, float scale)
{
	auto c = static_cast<Context*>(ctx);
	if (!c) return;
	const float r = 3.14159265f / 180.0f;
	c->manager->SetLocation(handle, 0.0f, 0.0f, 0.0f);
	c->manager->SetRotation(handle, rotateX * r, rotateY * r, -rotateZ * r);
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

// draws whichever of the effect's parts are shown, centred on x, y and sized for a screen referenceHeight tall
static void DrawAt(Context* c, int handle, float x, float y, int mirror, float referenceHeight)
{
	D3D11_VIEWPORT vp{};
	vp.TopLeftX = x - ViewportSize / 2.0f;
	vp.TopLeftY = y - ViewportSize / 2.0f;
	vp.Width = ViewportSize;
	vp.Height = ViewportSize;
	vp.MinDepth = 0.0f;
	vp.MaxDepth = 1.0f;
	c->context->RSSetViewports(1, &vp);

	// the projection [x,0,0,0 / 0,1,0,0 / 0,0,1,p / 0,0,0,1] with p = -(4096 / height), and the camera at z -10.
	// x is -1 to mirror it. The perspective is written for WebGL depth (-1..1); Direct3D keeps only 0..1, so z is
	// remapped to (z + w) / 2
	Effekseer::Matrix44 projection;
	projection.Indentity();
	projection.Values[0][0] = mirror ? -1.0f : 1.0f;
	projection.Values[1][1] = 1.0f;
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

// draws one effect centred on x, y (pixels on the texture). referenceHeight is the screen height the effect is sized
// for (an effect grows with the screen's height): 0 or less uses the texture's height.
// screenParts says what happens to the parts made to cover the whole screen (dims and full-screen flashes):
// 0 draws them as made (they shrink and grow with the effect), 1 leaves them out, and 2 draws them across the whole
// texture whatever the effect's size. scale is the size given to efk_set_transform, which full screen makes up for.
// hidden lists parts (numbered as efk_part_count counts them) left out of the draw; numbers past the end are ignored
EFK_API void efk_draw(void* ctx, int handle, float x, float y, int mirror, float referenceHeight, int screenParts,
					  float scale, const int* hidden, int hiddenCount)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || !c->targetView || !c->manager->Exists(handle)) return;
	if (referenceHeight <= 0.0f) referenceHeight = (float)c->targetHeight;

	auto effect = c->manager->GetEffect(handle);
	auto found = effect != nullptr ? c->parts.find(effect.Get()) : c->parts.end();
	if (found == c->parts.end())
	{
		DrawAt(c, handle, x, y, mirror, referenceHeight);
		return;
	}

	auto& parts = found->second;
	std::vector<bool> hide(parts.all.size(), false);
	for (int i = 0; hidden && i < hiddenCount; i++)
	{
		if (hidden[i] >= 0 && hidden[i] < (int)hide.size()) hide[hidden[i]] = true;
	}

	auto asMade = screenParts == ScreenPartsAsMade || !parts.hasScreen;
	if (!asMade && screenParts == ScreenPartsFullScreen)
	{
		// only the screen parts, centred on the texture and sized so the smallest of them spans its diagonal with a
		// margin, whichever way the effect is turned. A part S across is S * height / 20 pixels wide
		auto diagonal = std::sqrt((float)c->targetWidth * c->targetWidth + (float)c->targetHeight * c->targetHeight);
		auto size = parts.smallestScreen * std::max(scale, 0.0001f);
		ShowParts(parts, hide, true, false);
		DrawAt(c, handle, c->targetWidth / 2.0f, c->targetHeight / 2.0f, mirror, 20.0f * diagonal * 1.25f / size);
	}

	ShowParts(parts, hide, asMade, true);
	DrawAt(c, handle, x, y, mirror, referenceHeight);
	ShowAllParts(parts);
}

// starts drawing into a 3D scene: target and depth are views (ID3D11RenderTargetView*, ID3D11DepthStencilView*) of the
// same size that may be multisampled. Effects are hidden by what stands nearer in depth. picture is the scene so far as
// an ID3D11Texture2D* that isn't multisampled, and becomes the background distortion effects bend; null for none.
// seenDepth is a view (ID3D11ShaderResourceView*) of a plain copy of the depth, for parts to fade out into; null for none
EFK_API int efk_begin_scene(void* ctx, void* target, void* depth, void* picture, void* seenDepth, int width, int height)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || !target || width <= 0 || height <= 0) return 0;

	c->targetView = static_cast<ID3D11RenderTargetView*>(target);
	c->targetView->AddRef();
	c->targetWidth = width;
	c->targetHeight = height;
	c->context->OMGetRenderTargets(D3D11_SIMULTANEOUS_RENDER_TARGET_COUNT, c->savedTargets, &c->savedDepth);
	c->savedViewportCount = D3D11_VIEWPORT_AND_SCISSORRECT_OBJECT_COUNT_PER_PIPELINE;
	c->context->RSGetViewports(&c->savedViewportCount, c->savedViewports);

	if (picture)
	{
		auto texture = static_cast<ID3D11Texture2D*>(picture);
		D3D11_TEXTURE2D_DESC desc{};
		texture->GetDesc(&desc);
		if (desc.Format == DXGI_FORMAT_B8G8R8A8_TYPELESS) desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
		if (EnsureBackground(c, desc))
		{
			c->context->CopyResource(c->background, texture);
			static_cast<EffekseerRenderer::Renderer*>(c->renderer.Get())->SetBackground(c->backgroundRef);
		}
	}

	auto seen = static_cast<ID3D11ShaderResourceView*>(seenDepth);
	if (seen != c->sceneDepthView || (seen && c->sceneDepth == nullptr))
	{
		c->sceneDepth = seen ? EffekseerRendererDX11::CreateTexture(c->graphicsDevice, seen, nullptr, nullptr) : nullptr;
		c->sceneDepthView = seen;
	}

	c->context->OMSetRenderTargets(1, &c->targetView, static_cast<ID3D11DepthStencilView*>(depth));
	D3D11_VIEWPORT vp{};
	vp.Width = (float)width;
	vp.Height = (float)height;
	vp.MaxDepth = 1.0f;
	c->context->RSSetViewports(1, &vp);
	return 1;
}

// where the effect is among its own axes (x right, y up, z toward who looks at it): 12 numbers, three axes and a place.
// What an effect has already left behind stays where it was. Takes the place of efk_set_transform
EFK_API void efk_set_place(void* ctx, int handle, const float* place)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || !place) return;
	Effekseer::Matrix43 matrix;
	for (int row = 0; row < 4; row++)
		for (int column = 0; column < 3; column++) matrix.Value[row][column] = place[row * 3 + column];
	c->manager->SetMatrix(handle, matrix);
}

// draws one effect between efk_begin_scene and efk_end. view takes the effect's axes to the camera's, which looks along
// -z, without scaling; projection does the rest. Both are 16 numbers, for points written as rows. isOnTop draws it over
// everything, whatever stands nearer. hidden is as in efk_draw. showScreenParts draws the screen-wide parts across the
// whole picture, over the scene and under the rest of the effect; otherwise they're left out. fade is how far (in the
// effect's units) before something behind them its parts start to fade out, 0 for not at all, and fadesAll says all its
// flat parts do and not only those that turn to the camera
static void DrawWith(Context* c, int handle, const Effekseer::Matrix44& camera, const Effekseer::Matrix44& lens)
{
	c->renderer->SetTime(c->time);
	c->renderer->SetProjectionMatrix(lens);
	c->renderer->SetCameraMatrix(camera);
	c->renderer->BeginRendering();
	Effekseer::Manager::DrawParameter dp;
	dp.ZNear = 0.0f;
	dp.ZFar = 1.0f;
	dp.ViewProjectionMatrix = c->renderer->GetCameraProjectionMatrix();
	c->manager->DrawHandle(handle, dp);
	c->renderer->EndRendering();
}

EFK_API void efk_draw_scene(void* ctx, int handle, const float* view, const float* projection, int isOnTop, int showScreenParts,
							float fade, int fadesAll, const int* hidden, int hiddenCount)
{
	auto c = static_cast<Context*>(ctx);
	if (!c || !c->targetView || !view || !projection || !c->manager->Exists(handle)) return;

	Effekseer::Matrix44 camera, lens;
	for (int i = 0; i < 16; i++)
	{
		camera.Values[i / 4][i % 4] = view[i];
		lens.Values[i / 4][i % 4] = projection[i];
	}

	auto effect = c->manager->GetEffect(handle);
	auto found = effect != nullptr ? c->parts.find(effect.Get()) : c->parts.end();
	auto hasParts = found != c->parts.end();
	if (hasParts)
	{
		auto& parts = found->second;
		std::vector<bool> hide(parts.all.size(), false);
		for (int i = 0; hidden && i < hiddenCount; i++)
		{
			if (hidden[i] >= 0 && hidden[i] < (int)hide.size()) hide[hidden[i]] = true;
		}

		if (showScreenParts && parts.hasScreen)
		{
			// straight on and without depth, with the smallest of them spanning the picture's diagonal and a margin
			auto diagonal = std::sqrt((float)c->targetWidth * c->targetWidth + (float)c->targetHeight * c->targetHeight);
			auto units = parts.smallestScreen / 1.25f / diagonal;
			Effekseer::Matrix44 straight, all;
			straight.Indentity();
			straight.Values[3][2] = -500.0f;
			all.Indentity();
			all.Values[0][0] = 2.0f / (units * c->targetWidth);
			all.Values[1][1] = 2.0f / (units * c->targetHeight);
			all.Values[2][2] = -0.001f;
			ID3D11DepthStencilView* kept = nullptr;
			c->context->OMGetRenderTargets(0, nullptr, &kept);
			c->context->OMSetRenderTargets(1, &c->targetView, nullptr);
			ShowParts(parts, hide, true, false);
			DrawWith(c, handle, straight, all);
			c->context->OMSetRenderTargets(1, &c->targetView, kept);
			Release(kept);
		}

		ShowParts(parts, hide, false, true);
	}

	ID3D11DepthStencilView* depth = nullptr;
	if (isOnTop)
	{
		c->context->OMGetRenderTargets(0, nullptr, &depth);
		c->context->OMSetRenderTargets(1, &c->targetView, nullptr);
	}

	// how the depth's numbers become distances from the camera
	EffekseerRenderer::DepthReconstructionParameter back;
	back.ProjectionMatrix33 = lens.Values[2][2];
	back.ProjectionMatrix43 = lens.Values[2][3];
	back.ProjectionMatrix34 = lens.Values[3][2];
	back.ProjectionMatrix44 = lens.Values[3][3];
	auto fades = hasParts && fade > 0.0f && !isOnTop && c->sceneDepth != nullptr;
	std::vector<Effekseer::EffectNodeImplemented*> softened;
	if (fades)
	{
		softened = SoftenParts(found->second, fade / std::max(0.0001f, effect->GetMaginification()), fadesAll != 0);
		c->renderer->SetDepth(c->sceneDepth, back);
	}

	DrawWith(c, handle, camera, lens);
	if (fades)
	{
		c->renderer->SetDepth(nullptr, {});
		HardenParts(softened);
	}

	if (isOnTop)
	{
		c->context->OMSetRenderTargets(1, &c->targetView, depth);
		Release(depth);
	}
	if (hasParts) ShowAllParts(found->second);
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
