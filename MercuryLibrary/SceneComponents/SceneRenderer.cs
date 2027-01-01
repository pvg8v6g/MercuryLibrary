using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;
using MercuryLibrary.Effekseer;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// Draws a <see cref="Scene"/> with Direct3D 11 on Win2D's own device, onto a picture of Win2D's. Everything in it shares
/// one depth, Effekseer's effects as well. A canvas with a <see cref="ScenePicture"/> has its own; make one to draw a scene
/// into a picture of yours. Use one from one thread at a time, and for one scene: it keeps what that scene needs.
/// </summary>
public sealed partial class SceneRenderer : IDisposable
{
    #region Constants

    private const uint SunSize = 4096;

    // tiles: the most it sees from side to side, and how deep it is at least, which is what the shaders' small distances are made for
    private const float MostSunWide = 120;
    private const float LeastSunDeep = 79;

    // what hasn't been in the scene for this many frames is given back
    private const long Kept = 1800;

    private const int MostMaking = 2;

    // how many tiles out of view land is kept ready
    private const float KeptLand = 30;

    // the marks in the stencil: nobody gets a line for being behind something marked as thin, or behind the body itself.
    // Ground and props dry at their own speed after water has left them, and bodies aren't wet at all
    private const uint Solid = 0;
    private const uint Marked = 1;
    private const uint Prop = 2;
    private const uint Body = 4;

    #endregion

    #region Structures

    [StructLayout(LayoutKind.Sequential)]
    private struct Frame
    {
        public Matrix4x4 View;
        public Matrix4x4 Sun;
        public Vector4 ToSun;
        public Vector4 ToEye;
        public Vector4 Screen;
        public Vector4 InShade;
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct PartNumbers(Vector4 Colour, float HoleAt, float Opacity, float Feet, float Blend, Vector4 Paint);

    [StructLayout(LayoutKind.Sequential)]
    private record struct Laid(Vector3 At, float TilesPerPixel, Vector2 TexturesAt, float RepeatsPerTile, float TextureCount);

    // one of many props that look the same, as the shader takes it
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Copy(Vector4 East, Vector4 North, Vector4 Up, Vector4 Tint);

    // props drawn in one go: how many there are for the sun and for the camera, one after the other in the copies
    private readonly record struct Group(LoadedModel Model, IReadOnlyCollection<string> HiddenParts, bool IsThin, uint First, uint ForSun, uint ForEye, (uint First, uint Count)[] ForLights, ScenePaint Paint, SceneModel? SeenThrough);

    // a land on the graphics card. Its shape is made on another thread, before it comes into view if there's time
    private sealed class LandParts(IntPtr device, IntPtr context, ScenePictures pictures) : IDisposable
    {
        private TerrainImage? _overlay;
        private IntPtr _overlayPicture, _overlaySeen;

        public LandPicture<TerrainImage> Ground { get; } = new(x => pictures.Ready(x, false), x => pictures.Replaced(x, false));

        public LandPicture<GroundDetail> Detail { get; } = new(x => pictures.Ready(x.Picture, false), x => pictures.Replaced(x.Picture, false));

        public LandPicture<TerrainImage> Cover { get; } = new(x => pictures.Ready(x, false), x => pictures.Replaced(x, false));

        public LandPicture<IReadOnlyList<TerrainImage>> Shares { get; } = new(pictures.ReadyAll, x => pictures.Replaced(x, false));

        public LandPicture<IReadOnlyList<TerrainImage>> GroundShares { get; } = new(pictures.ReadyAll, x => pictures.Replaced(x, false));

        private LandShape? _shape;
        private Task<LandShape>? _making;
        private LandAround? _wanted;

        public bool HasShape => _shape is not null;

        public bool IsMaking => _making is { IsCompleted: false };

        // the shape it has now. One that's needed is waited for the first time; a change shows when it's done
        public LandShape? Shape(SceneLand land, SceneLand[] lands, bool isNeeded)
        {
            if (_making is null)
            {
                var around = new LandAround(land, lands);
                var isNew = _wanted is null || !around.IsSameAs(_wanted);
                _wanted = around;
                if (isNew) _making = Task.Run(() => new LandShape(device, around));
            }

            if (_making is not null && (_making.IsCompleted || (isNeeded && _shape is null)))
            {
                var made = _making.GetAwaiter().GetResult();
                _shape?.Dispose();
                (_shape, _making) = (made, null);
            }

            return _shape;
        }

        // it changes while it's painted on, so it's put in the same place every time
        public IntPtr Overlay(TerrainImage? overlay)
        {
            if (ReferenceEquals(overlay, _overlay)) return _overlaySeen;

            if (overlay is null || overlay.Width != _overlay?.Width || overlay.Height != _overlay.Height)
            {
                ReleaseOverlay();
                if (overlay is null) return IntPtr.Zero;

                _overlayPicture = D3D11.CreateTexture(device, new D3D11.TextureDesc
                {
                    Width = (uint) overlay.Width, Height = (uint) overlay.Height, MipLevels = 0, ArraySize = 1, SampleCount = 1, Format = D3D11.FormatRgba8,
                    BindFlags = D3D11.BindShaderResource | D3D11.BindRenderTarget, Misc = D3D11.MiscGenerateMips
                });
                _overlaySeen = D3D11.CreateShaderResourceView(device, _overlayPicture);
            }

            _overlay = overlay;
            D3D11.Update<byte>(context, _overlayPicture, overlay.Pixels, (uint) overlay.Width * 4);
            D3D11.GenerateMips(context, _overlaySeen);
            return _overlaySeen;
        }

        private void ReleaseOverlay()
        {
            D3D11.Release(ref _overlaySeen);
            D3D11.Release(ref _overlayPicture);
            _overlay = null;
        }

        // the device has to outlive what's being made on it
        public void Dispose()
        {
            ReleaseOverlay();

            // its own pictures go with it, the textures it shares with other land stay a while
            Ground.Of(null, false);
            Detail.Of(null, false);
            Cover.Of(null, false);
            Shares.Of(null, false);
            GroundShares.Of(null, false);
            if (_making is not null) _making.GetAwaiter().GetResult().Dispose();
            _making = null;
            _shape?.Dispose();
            _shape = null;
        }
    }

    #endregion

    #region Fields

    private CanvasDevice? _canvasDevice;
    private IntPtr _device, _context, _context1, _state;

    private IntPtr _bodyLayout, _propLayout, _landLayout;
    private IntPtr _bodyVertex, _bodySun, _bodyLine, _bodyHidden, _bodyHiddenLine, _bodyHiddenEdge, _propVertex, _propSun, _propLine, _landVertex, _landSun;
    private IntPtr _modelPixel, _modelSunPixel, _linePixel, _hiddenLinePixel, _hiddenEdgePixel, _landPixel, _coverVertex, _depthPixel, _waterVertex, _waterPixel, _wetPixel;
    private IntPtr _frameNumbers, _partNumbers, _landNumbers, _laidNumbers, _waterNumbers;
    private IntPtr _front, _back, _both;
    private IntPtr _deep, _hidden, _aroundHidden, _onlyMarked;
    private IntPtr _seeThrough, _noColor;
    private IntPtr _clamp, _wrap, _shadow, _smooth;
    private IntPtr _sunDepth, _sunView, _sunSeen;

    private uint _width, _height, _samples;
    private IntPtr _color, _colorView, _plainView, _depth, _depthView, _depthSeen, _flat, _flatSeen, _far, _farView, _farSeen;

    private IntPtr _copies;
    private List<(string Part, double Milliseconds)>? _times;
    private long _timed;
    private Sight _eye;
    private int _copyRoom;
    private IntPtr _white, _even, _whites;
    private readonly Dictionary<LoadedModel, ModelParts> _models = [];
    private ScenePictures? _pictures;
    private readonly Dictionary<SceneModel, IntPtr> _bodies = [];
    private readonly Dictionary<SceneLand, LandParts> _lands = [];
    private readonly Dictionary<SceneWater, WaterParts> _waters = [];
    private readonly EffekseerRenderer _effects = new();
    private long _frame;

    #endregion

    #region Drawing

    /// <summary>Draws the scene over all of a picture. Seconds only go up, and move the effects on.</summary>
    public void Draw(CanvasDevice device, CanvasRenderTarget target, Scene scene, double seconds)
    {
        _times = scene.Timed is null ? null : [];
        _timed = Stopwatch.GetTimestamp();
        _effects.BeginFrame(device, seconds);
        if (!ReferenceEquals(device, _canvasDevice)) LeavePictures();
        DrawPictures(device, target, scene, seconds);
        Took("flat pictures");
        using (device.Lock())
        {
            Took("waiting for the device");
            EnsureDevice(device);

            // from here on the state is our own, so nothing Win2D set is changed
            var previous = D3D11.SwapState(_context1, _state);
            try
            {
                var size = target.SizeInPixels;
                EnsurePicture(size.Width, size.Height);
                Draw(scene, seconds);
                var texture = Direct3DInterop.GetDxgiInterface(target, Direct3DInterop.Texture2D);
                if (texture == IntPtr.Zero) throw new InvalidOperationException("The picture has no Direct3D texture.");

                D3D11.Copy(_context, texture, _flat);
                D3D11.Release(ref texture);
            }
            finally
            {
                D3D11.ClearState(_context);
                var ours = D3D11.SwapState(_context1, previous);
                D3D11.Release(ref ours);
                D3D11.Release(ref previous);
            }

            Took("handing it over");
        }

        _effects.EndFrame(device);
        Took("effects");
        if (_times is { } times) scene.Timed?.Invoke(times);
    }

    // what went on since the last part ended
    private void Took(string part)
    {
        if (_times is null) return;

        var now = Stopwatch.GetTimestamp();
        _times.Add((part, Stopwatch.GetElapsedTime(_timed, now).TotalMilliseconds));
        _timed = now;
    }

    private void Draw(Scene scene, double seconds)
    {
        _frame++;
        var (camera, sun) = (scene.Camera, scene.Sun);
        var aspect = (float) _width / _height;
        var view = camera.ViewLens(aspect);
        SceneLand[] lands = [.. scene.Lands.Now.Where(x => x is { IsShown: true, Heights: not null })];
        var (sunView, toSun, deep, lowest) = SunView(camera, sun, aspect, lands, scene.Models.Now);
        var frame = new Frame
        {
            View = view, Sun = sunView, ToSun = new Vector4(toSun, sun.HasShadows ? Math.Clamp(sun.Strength, 0, 1) : 0), ToEye = new Vector4(camera.ToEye, LeastSunDeep / deep),
            Screen = new Vector4(_width, _height, scene.LineWidth > 0 ? MathF.Max(1, scene.LineWidth * _height / camera.Tall) : 0, scene.Bumpiness),
            InShade = new Vector4(sun.InShade, 1f / SunSize)
        };

        Took("the sun's view");

        // who's where. Whoever's shadow falls into view counts as well
        var eyeSees = new Sight(view);

        // the sun's picture is square and covers everything in view. Most of what's in it throws its shadow somewhere else
        var sunSees = new Shade(eyeSees, new Sight(sunView), toSun, lowest);
        _eye = eyeSees;
        List<SceneModel> bodies = [], props = [];
        foreach (var model in scene.Models.Now)
        {
            if (!model.IsShown || model.Opacity <= 0) continue;

            if (model.IsSeenThrough || model.Motions.Count > 0) bodies.Add(model);
            else props.Add(model);
        }

        Took("who's where");
        var lights = LightsIn(scene, seconds, eyeSees, aspect);
        var casting = CastingOf(lights, lands, bodies, props);
        Took("what lamps shine on");
        var groups = Gather(props, eyeSees, sunSees, sun.HasShadows, casting);
        SceneModel[] forSun = sun.HasShadows ? [.. bodies.Where(x => x is { HasShadow: true, Opacity: >= 1 } && sunSees.Sees(x))] : [];
        SceneModel[] inView = [.. bodies.Where(x => Sees(eyeSees, x))];
        SceneModel[] forEye = [.. inView.Where(x => x.Opacity >= 1)];
        foreach (var body in forSun.Union(inView).Union(casting.SelectMany(x => x.Bodies))) Pose(body);

        Took("props and poses");

        // land near the view stays on the graphics card, and what throws a shadow into it. The rest of a big world doesn't
        foreach (var gone in _lands.Keys.Except(lands.Where(x => eyeSees.Sees(x, KeptLand) || sunSees.Sees(x))).ToArray())
        {
            _lands[gone].Dispose();
            _lands.Remove(gone);
        }

        // and those who've left the scene give back their bones
        if (_bodies.Count > bodies.Count)
        {
            foreach (var gone in _bodies.Keys.Except(bodies).ToArray())
            {
                var buffer = _bodies[gone];
                D3D11.Release(ref buffer);
                _bodies.Remove(gone);
            }
        }

        Took("letting go of land");
        Ready(lands, scene.Models.Now, eyeSees, sunSees);
        Took("readying land and models");
        D3D11.Update<Frame>(_context, _frameNumbers, [frame]);
        D3D11.SetConstants(_context, 1, _frameNumbers);
        D3D11.SetSampler(_context, 8, _shadow);
        D3D11.SetBlend(_context, IntPtr.Zero);

        // what the sun sees
        D3D11.SetPicture(_context, 8, IntPtr.Zero);
        D3D11.SetTarget(_context, IntPtr.Zero, _sunView, SunSize, SunSize);
        D3D11.ClearDepth(_context, _sunView);
        D3D11.SetDepthState(_context, _deep, Solid);
        if (sun.HasShadows)
        {
            DrawLands([.. lands.Where(x => sunSees.Sees(x) && (_frame == 1 || _lands.ContainsKey(x) || eyeSees.Sees(x, 0)))], lands, true, eyeSees, null, sunSees);
            D3D11.SetRasterizer(_context, _both);
            foreach (var body in forSun) DrawBody(body, _bodySun, IntPtr.Zero, true);
            foreach (var group in groups) DrawProps(group, _propSun, IntPtr.Zero, true);
        }

        Took("sun shadows");
        DrawLightShadows(casting, groups, lands, frame);
        Took("lamp shadows");

        // and what we see
        D3D11.SetTarget(_context, _colorView, _depthView, _width, _height);
        D3D11.ClearColor(_context, _colorView, Linear(scene.Sky));
        D3D11.ClearDepth(_context, _depthView);
        D3D11.SetPicture(_context, 8, _sunSeen);
        SceneLand[] seen = [.. lands.Where(x => eyeSees.Sees(x, 0))];
        DrawLands(seen, lands, false, eyeSees, scene.Brush);
        Took("land");
        foreach (var group in groups.Where(x => x.SeenThrough is null))
        {
            D3D11.SetDepthState(_context, _deep, group.IsThin ? Marked : Prop);
            D3D11.SetRasterizer(_context, _front);
            DrawProps(group, _propVertex, _modelPixel, false);
            if (frame.Screen.Z <= 0) continue;

            D3D11.SetRasterizer(_context, _back);
            DrawProps(group, _propLine, _linePixel, false);
        }

        DrawContacts(inView.Concat(props.Where(x => x.Contact > 0 && Sees(eyeSees, x))), camera, view);

        // before they're drawn themselves, so that an arm behind their own back doesn't count as hidden
        foreach (var body in forEye.Where(x => !x.IsSeenThrough)) DrawWhole(body, frame.Screen.Z > 0);
        SceneModel[] seenThrough = [.. forEye.Where(x => x.IsSeenThrough)];
        D3D11.SetRasterizer(_context, _both);
        D3D11.SetDepthState(_context, _hidden, Marked);
        foreach (var body in seenThrough) DrawBody(body, _bodyHidden, IntPtr.Zero, false);
        D3D11.SetDepthState(_context, _aroundHidden, Marked);
        D3D11.SetBlend(_context, _seeThrough);
        foreach (var body in seenThrough) DrawBody(body, _bodyHiddenLine, _hiddenLinePixel, false);
        foreach (var body in seenThrough) DrawBody(body, _bodyHiddenEdge, _hiddenEdgePixel, false);
        D3D11.SetBlend(_context, IntPtr.Zero);
        foreach (var body in seenThrough) DrawWhole(body, frame.Screen.Z > 0);

        Took("props and people");
        DrawWaters(scene, camera, view, seconds, eyeSees);
        DrawWaterfalls(scene, camera, view, seconds, eyeSees);
        Took("water");
        DrawSeeThrough([.. inView.Where(x => x.Opacity < 1)], [.. groups.Where(x => x.SeenThrough is not null)], camera);
        DrawFog();
        DrawLights(scene, lights, camera, view, seconds);
        DrawCards(scene, camera, view, seconds, true);
        DrawCards(scene, camera, view, seconds, false);
        DrawEffects(scene, camera, aspect);
        D3D11.Resolve(_context, _flat, _color, D3D11.FormatBgra8Screen);
        Took("fog, lamps and cards");
        _pictures!.GiveBackReplaced();
        if (_frame % 120 == 0) GiveBack();
    }

    // the sun's picture covers everything in view, and moves in whole pixels so that the shadows' edges stay still
    // as wide and deep as the land in view takes: high and low land is seen from further off than level ground. Its size goes in
    // steps and it moves by whole pixels, or the shadows would flicker while the camera moves
    private static (Matrix4x4 View, Vector3 To, float Deep, float Lowest) SunView(SceneCamera camera, SceneSun sun, float aspect, SceneLand[] lands, IReadOnlyList<SceneModel> models)
    {
        const float sizeStep = 4, deepStep = 8, toCasters = 40;
        var to = Vector3.Normalize(sun.To);
        var turned = Matrix4x4.CreateLookAt(to, Vector3.Zero, MathF.Abs(to.Z) > 0.999f ? Vector3.UnitY : Vector3.UnitZ);
        var middle = Vector3.Transform(camera.Middle, turned);
        var least = Math.Clamp(MathF.Max(camera.Tall * aspect, camera.Tall * 2) + 5, 6, 60) / 2;
        var (low, high) = (middle - new Vector3(least), middle + new Vector3(least));
        var lowest = camera.Middle.Z - 1;
        if (sun.HasShadows)
        {
            var (eye, step) = (new Sight(camera.ViewLens(aspect)), MathF.Max(2, camera.Tall / 12));
            foreach (var land in lands.Where(x => eye.Sees(x, 0)))
            {
                var (from, until) = land.Box;
                var part = step * 6;
                for (var top = from.Y; top <= until.Y; top += part)
                for (var left = from.X; left <= until.X; left += part)
                {
                    // most of a big land isn't in view
                    if (!eye.Sees(new Vector3(left, top, from.Z), new Vector3(left + part, top + part, until.Z), 0)) continue;

                    for (var y = top; y < top + part && y <= until.Y; y += step)
                    for (var x = left; x < left + part && x <= until.X; x += step) Ground(land, x, y);
                }
            }

            foreach (var model in models.Where(x => x is { IsShown: true, Opacity: > 0 } && Sees(eye, x))) Add(Vector3.Transform(model.Model.Middle, model.InWorld), model.ReachAtRest);

            void Ground(SceneLand land, float x, float y)
            {
                var ground = land.Heights!.GroundAt((x - land.At.X) * land.PixelsPerTile, (land.At.Y - y) * land.PixelsPerTile);
                var spot = new Vector3(x, y, land.At.Z + (ground / land.PixelsPerTile));
                if (float.IsNaN(ground) || !eye.Sees(spot, step)) return;

                lowest = MathF.Min(lowest, spot.Z);
                Add(spot, step);
            }

            (low, high) = (Vector3.Max(low, middle - new Vector3(MostSunWide / 2)), Vector3.Min(high, middle + new Vector3(MostSunWide / 2)));
        }

        var wide = MathF.Ceiling(MathF.Max(high.X - low.X, high.Y - low.Y) / sizeStep) * sizeStep;
        var deep = MathF.Max(LeastSunDeep, MathF.Ceiling((high.Z - low.Z + toCasters) / deepStep) * deepStep);
        var (centre, pixel) = ((low + high) / 2, wide / SunSize);
        return (turned * Matrix4x4.CreateTranslation(-MathF.Round(centre.X / pixel) * pixel, -MathF.Round(centre.Y / pixel) * pixel, -low.Z - deep) * Matrix4x4.CreateOrthographic(wide, wide, 0, deep), to, deep, lowest - 1);

        void Add(Vector3 spot, float reach)
        {
            spot = Vector3.Transform(spot, turned);
            (low, high) = (Vector3.Min(low, spot - new Vector3(reach)), Vector3.Max(high, spot + new Vector3(reach)));
        }
    }

    private static Vector4 Linear(Vector4 colour)
    {
        static float One(float x) => x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f);
        return new Vector4(One(colour.X), One(colour.Y), One(colour.Z), colour.W);
    }

    #endregion

    #region Land

    // what's near the view is made on other threads before it's seen
    private void Ready(SceneLand[] lands, SceneModel[] models, Sight eye, Shade sun)
    {
        _pictures!.Frame = _frame;
        foreach (var land in lands.Where(x => eye.Sees(x, KeptLand) || sun.Sees(x)))
        {
            // a few at a time, or they'd take the graphics card from the picture that's being drawn
            if (_lands.Values.Count(x => x.IsMaking) + _pictures.Unfinished > MostMaking && !_lands.ContainsKey(land)) continue;

            _ = PartsOf(land).Shape(land, lands, false);
            if (!eye.Sees(land, KeptLand)) continue;

            _ = Pictures(land, false);
            if (land.Rock is { Kinds.Count: > 0 } rock) _ = _pictures.ReadyRocks(rock.Kinds);
            if (land.Surface is { Textures.Count: > 0 } surface) _ = _pictures.ReadyAll(surface.Textures);
        }

        foreach (var model in models.Where(x => eye.Sees(x.At, KeptLand)).Select(x => x.Model).Distinct())
        foreach (var part in PartsOf(model).Parts)
        {
            if (model.Pictures.GetValueOrDefault(part.Colours) is { } colours) _ = _pictures.Ready(colours, true);
            if (model.Pictures.GetValueOrDefault(part.Bumps) is { } bumps) _ = _pictures.Ready(bumps, false);
        }
    }

    private LandParts PartsOf(SceneLand land)
    {
        if (!_lands.TryGetValue(land, out var parts)) _lands[land] = parts = new LandParts(_device, _context, _pictures!);
        return parts;
    }

    private (IntPtr Ground, IntPtr GroundShares, IntPtr Detail, IntPtr Cover, IntPtr Shares) Pictures(SceneLand land, bool isNeeded)
    {
        var (parts, rock) = (PartsOf(land), land.Rock);
        return (parts.Ground.Of(land.Surface is null ? land.Ground : null, isNeeded), parts.GroundShares.Of(land.Surface is { Shares.Count: > 0 } surface ? surface.Shares : null, isNeeded), parts.Detail.Of(land.Detail, isNeeded), parts.Cover.Of(rock?.Cover, isNeeded), parts.Shares.Of(rock is { Shares.Count: > 0 } ? rock.Shares : null, isNeeded));
    }

    private void SetPictures(SceneLand land)
    {
        var (ground, groundShares, detail, cover, shares) = Pictures(land, true);
        D3D11.SetTexture(_context, 0, Or(ground, _white), _clamp);
        D3D11.SetTexture(_context, 1, Or(PartsOf(land).Overlay(land.Overlay), _white), _clamp);
        D3D11.SetTexture(_context, 2, Or(detail, _white), _clamp);
        D3D11.SetTexture(_context, 3, Or(cover, _white), _clamp);
        D3D11.SetTexture(_context, 4, Or(shares, _whites), _clamp);
        D3D11.SetTexture(_context, 5, land.Rock is { Kinds.Count: > 0 } rock ? _pictures!.OfRocks(rock.Kinds) : _whites, _wrap);
        D3D11.SetPicture(_context, 6, land.Surface is { Textures.Count: > 0 } surface ? _pictures!.ReadyAll(surface.Textures).GetAwaiter().GetResult() : _whites);
        D3D11.SetPicture(_context, 7, Or(groundShares, _whites));

        static IntPtr Or(IntPtr view, IntPtr without) => view == IntPtr.Zero ? without : view;
    }

    // whether some of a land's ground is in the picture, and not only the box round all of its heights. The first picture has all of it
    private bool IsNeeded(SceneLand land)
    {
        const float step = 1;
        if (_frame == 1) return true;
        if (land.CanComeLater || !_eye.Sees(land, 0)) return false;

        var (low, high) = land.Box;
        for (var y = low.Y; y <= high.Y; y += step)
        for (var x = low.X; x <= high.X; x += step)
        {
            var ground = land.Heights!.GroundAt((x - land.At.X) * land.PixelsPerTile, (land.At.Y - y) * land.PixelsPerTile);
            if (!float.IsNaN(ground) && _eye.Sees(new Vector3(x, y, land.At.Z + (ground / land.PixelsPerTile)), step * 2)) return true;
        }

        return false;
    }

    private void DrawLands(SceneLand[] lands, SceneLand[] all, bool isForSun, Sight sight, SceneBrush? brush, Shade? shade = null)
    {
        if (lands.Length == 0) return;

        D3D11.SetLayout(_context, _landLayout);
        D3D11.SetShaders(_context, isForSun ? _landSun : _landVertex, isForSun ? IntPtr.Zero : _landPixel);
        D3D11.SetRasterizer(_context, _both);
        D3D11.SetDepthState(_context, _deep, Solid);
        D3D11.SetConstants(_context, 0, _landNumbers);
        D3D11.SetConstants(_context, 4, _laidNumbers);
        foreach (var land in lands)
        {
            var parts = PartsOf(land);

            // nobody waits for land that isn't in the picture, it comes when it's made
            if (parts.Shape(land, all, !parts.HasShape && IsNeeded(land)) is not { } shape) continue;

            var heights = shape.Heights;
            var hasStones = land is { HasStones: true, Rock.Kinds.Count: > 0 };

            D3D11.Update<Laid>(_context, _laidNumbers, [new Laid(land.At, 1 / land.PixelsPerTile, land.Surface is { } s ? new Vector2(land.At.X - s.Origin.X, s.Origin.Y - land.At.Y) : default, 1 / (land.Surface?.RepeatSize ?? 1), Math.Min(land.Surface?.Textures.Count ?? 0, GroundSurface.MostTextures))]);
            if (isForSun)
            {
                shape.Draw(_context, hasStones, IsSeen);
                continue;
            }

            SetPictures(land);
            var ring = brush is { } one ? new Vector3(one.At.X - land.At.X, land.At.Y - one.At.Y, one.Size / 2) * land.PixelsPerTile : default;
            D3D11.Update(_context, _landNumbers, [TerrainParts.ConstantsFor(heights, new TerrainFrame(0, 0, 96, heights, land.Ground, 0, land.Shading, default, default, land.Overlay, ring, land.IsGroundTilted, land.Rock, parts.Detail.Shown, true))]);
            shape.Draw(_context, hasStones, IsSeen);
            continue;

            bool IsSeen(Vector3 low, Vector3 high)
            {
                var (from, to) = (land.At + (new Vector3(low.X, -high.Z, low.Y) / land.PixelsPerTile), land.At + (new Vector3(high.X, -low.Z, high.Y) / land.PixelsPerTile));
                return shade is { } sun ? sun.Sees(from, to) : sight.Sees(from, to, 0);
            }
        }
    }

    #endregion

    #region Models

    // what a camera sees, for leaving out what it doesn't
    // what can throw a shadow of the sun into the picture: something on its way down along the light, to the lowest ground in
    // view, comes through what's seen
    private readonly struct Shade(Sight eye, Sight sun, Vector3 toSun, float lowest)
    {
        public bool Sees(SceneModel model)
        {
            var (middle, reach) = (Vector3.Transform(model.Model.Middle, model.InWorld), model.Reach);
            return sun.Sees(middle, reach) && eye.SeesAlong(middle - new Vector3(reach), middle + new Vector3(reach), Down(middle.Z + reach));
        }

        public bool Sees(SceneLand land)
        {
            var (low, high) = land.Box;
            return Sees(low, high);
        }

        public bool Sees(Vector3 low, Vector3 high) => sun.Sees(low, high, 0) && eye.SeesAlong(low, high, Down(high.Z));

        private Vector3 Down(float from) => toSun * (-MathF.Max(0, from - lowest) / MathF.Max(toSun.Z, 0.05f));
    }

    private readonly struct Sight(Matrix4x4 m)
    {
        private readonly Plane _left = Side(m, m.M11, m.M21, m.M31, m.M41), _right = Side(m, -m.M11, -m.M21, -m.M31, -m.M41),
            _low = Side(m, m.M12, m.M22, m.M32, m.M42), _high = Side(m, -m.M12, -m.M22, -m.M32, -m.M42);

        public bool Sees(Vector3 middle, float reach) =>
            Plane.DotCoordinate(_left, middle) > -reach && Plane.DotCoordinate(_right, middle) > -reach && Plane.DotCoordinate(_low, middle) > -reach && Plane.DotCoordinate(_high, middle) > -reach;

        // whether any of a land is within this many tiles of what's seen
        public bool Sees(SceneLand land, float away)
        {
            var (low, high) = land.Box;
            return Sees(low, high, away);
        }

        public bool Sees(Vector3 low, Vector3 high, float away)
        {
            return IsIn(_left) && IsIn(_right) && IsIn(_low) && IsIn(_high);

            // the corner of its box that lies furthest to the inside
            bool IsIn(Plane side) => Plane.DotCoordinate(side, new Vector3(side.Normal.X > 0 ? high.X : low.X, side.Normal.Y > 0 ? high.Y : low.Y, side.Normal.Z > 0 ? high.Z : low.Z)) > -away;
        }

        // the same for a box anywhere along a way
        public bool SeesAlong(Vector3 low, Vector3 high, Vector3 way)
        {
            return IsIn(_left) && IsIn(_right) && IsIn(_low) && IsIn(_high);

            bool IsIn(Plane side) => Plane.DotCoordinate(side, new Vector3(side.Normal.X > 0 ? high.X : low.X, side.Normal.Y > 0 ? high.Y : low.Y, side.Normal.Z > 0 ? high.Z : low.Z)) + MathF.Max(0, Vector3.Dot(side.Normal, way)) > 0;
        }

        private static Plane Side(Matrix4x4 m, float x, float y, float z, float w) => Plane.Normalize(new Plane(m.M14 + x, m.M24 + y, m.M34 + z, m.M44 + w));
    }

    private static bool Sees(Sight sight, SceneModel model) =>
        sight.Sees(Vector3.Transform(model.Model.Middle, model.InWorld), model.Reach);

    // props that look the same, drawn in one go, with where each one stands put on the graphics card
    private List<Group> Gather(List<SceneModel> props, Sight eye, Shade sun, bool hasShadows, List<LightSide> casting)
    {
        var groups = new List<Group>();
        var copies = new List<Copy>();
        Dictionary<LoadedModel, SceneModel[]>[] lit = [.. casting.Select(x => x.Props.GroupBy(p => p.Model).ToDictionary(p => p.Key, p => p.ToArray()))];

        // most of a big world isn't anywhere near the view
        var inLight = casting.SelectMany(x => x.Props).ToHashSet();
        foreach (var same in props.Where(x => Sees(eye, x) || (hasShadows && sun.Sees(x)) || inLight.Contains(x)).GroupBy(x => (x.Model, x.HiddenParts, x.IsThin, x.Paint, SeenThrough: x.Opacity < 1 ? x : null)))
        {
            var first = (uint) copies.Count;
            if (hasShadows && same.Key.SeenThrough is null) copies.AddRange(same.Where(x => x.HasShadow && sun.Sees(x)).Select(Copied));
            var forSun = (uint) copies.Count - first;
            copies.AddRange(same.Where(x => Sees(eye, x)).Select(Copied));
            var forEye = (uint) copies.Count - first - forSun;
            var forLights = new (uint First, uint Count)[lit.Length];
            for (var i = 0; i < lit.Length; i++)
            {
                var start = (uint) copies.Count;
                if (same.Key.SeenThrough is null && lit[i].TryGetValue(same.Key.Model, out var own)) copies.AddRange(own.Where(x => ReferenceEquals(x.HiddenParts, same.Key.HiddenParts) && x.IsThin == same.Key.IsThin && x.Paint == same.Key.Paint).Select(Copied));
                forLights[i] = (start, (uint) copies.Count - start);
            }

            if (copies.Count > first) groups.Add(new Group(same.Key.Model, same.Key.HiddenParts, same.Key.IsThin, first, forSun, forEye, forLights, same.Key.Paint, same.Key.SeenThrough));
        }

        if (copies.Count == 0) return groups;

        if (copies.Count > _copyRoom)
        {
            D3D11.Release(ref _copies);
            _copyRoom = (int) BitOperations.RoundUpToPowerOf2((uint) copies.Count);
            _copies = D3D11.CreateBuffer<Copy>(_device, new Copy[_copyRoom], D3D11.BindVertices, D3D11.UsageDefault);
        }

        copies.AddRange(Enumerable.Repeat(default(Copy), _copyRoom - copies.Count));
        D3D11.Update<Copy>(_context, _copies, CollectionsMarshal.AsSpan(copies));
        return groups;

        static Copy Copied(SceneModel x)
        {
            var place = x.InWorld;
            return new Copy(new Vector4(place.M11, place.M21, place.M31, place.M41), new Vector4(place.M12, place.M22, place.M32, place.M42), new Vector4(place.M13, place.M23, place.M33, place.M43), new Vector4(x.Tint, 1));
        }
    }

    private void DrawProps(Group group, IntPtr vertex, IntPtr pixel, bool isForSun) =>
        DrawProps(group, vertex, pixel, isForSun, isForSun ? group.First : group.First + group.ForSun, isForSun ? group.ForSun : group.ForEye);

    private void DrawProps(Group group, IntPtr vertex, IntPtr pixel, bool isForSun, uint first, uint count)
    {
        if (count == 0) return;

        D3D11.SetLayout(_context, _propLayout);
        D3D11.SetPoints(_context, 1, _copies, (uint) Marshal.SizeOf<Copy>());
        DrawParts(group.Model, group.HiddenParts, vertex, pixel, isForSun, Vector3.One, group.Paint, group.SeenThrough?.Opacity ?? 1, 0, x => D3D11.DrawCopies(_context, (uint) x.CornerCount, (uint) x.FirstCorner, count, first));
    }

    // as it's seen, with the line around it
    private void DrawWhole(SceneModel body, bool isLined)
    {
        D3D11.SetDepthState(_context, _deep, body.IsThin ? Marked : Body);
        D3D11.SetRasterizer(_context, _front);
        DrawBody(body, _bodyVertex, _modelPixel, false);
        if (!isLined) return;

        D3D11.SetRasterizer(_context, _back);
        DrawBody(body, _bodyLine, _linePixel, false);
    }

    // what only half shows, from the back to the front. Its depth comes first, so its own far side doesn't show through it
    private void DrawSeeThrough(SceneModel[] bodies, Group[] props, SceneCamera camera)
    {
        if (bodies.Length + props.Length == 0) return;

        D3D11.SetTarget(_context, _colorView, _depthView, _width, _height);
        D3D11.SetDepthState(_context, _deep, Marked);
        var all = bodies.Select(x => (Model: x, Draw: (Action) (() => DrawBody(x, _bodyVertex, _modelPixel, false))))
            .Concat(props.Select(x => (Model: x.SeenThrough!, Draw: (Action) (() => DrawProps(x, _propVertex, _modelPixel, false)))));
        foreach (var (_, draw) in all.OrderBy(x => Vector3.Dot(Vector3.Transform(x.Model.Model.Middle, x.Model.InWorld), camera.ToEye)))
        {
            D3D11.SetBlend(_context, _noColor);
            draw();
            D3D11.SetBlend(_context, _seeThrough);
            draw();
        }

        D3D11.SetBlend(_context, IntPtr.Zero);
    }

    private void DrawBody(SceneModel body, IntPtr vertex, IntPtr pixel, bool isForSun)
    {
        D3D11.SetLayout(_context, _bodyLayout);
        D3D11.SetConstants(_context, 2, _bodies[body]);
        DrawParts(body.Model, body.HiddenParts, vertex, pixel, isForSun, body.Tint, body.Paint, body.Opacity, body.InWorld.Translation.Z, x => D3D11.DrawIndexed(_context, (uint) x.CornerCount, (uint) x.FirstCorner));
    }

    private void DrawParts(LoadedModel model, IReadOnlyCollection<string> hidden, IntPtr vertex, IntPtr pixel, bool isForSun, Vector3 tint, ScenePaint paint, float opacity, float feet, Action<ModelPart> draw)
    {
        var parts = PartsOf(model);
        var (laid, blend) = (new Vector4(paint.Colour.R, paint.Colour.G, paint.Colour.B, Math.Clamp(paint.Strength, 0, 1) * 255) / 255, paint.Blend is { } by ? (int) by + 1 : 0);
        parts.Set(_context);
        D3D11.SetSampler(_context, 0, _wrap);
        D3D11.SetConstants(_context, 3, _partNumbers);
        foreach (var part in parts.Parts)
        {
            if (hidden.Count > 0 && hidden.Contains(part.Name)) continue;

            D3D11.Update<PartNumbers>(_context, _partNumbers, [new PartNumbers(part.Colour * new Vector4(tint, 1), part.HasHoles ? 0.5f : -1, opacity, feet, blend, laid)]);
            D3D11.SetShaders(_context, vertex, isForSun && part.HasHoles ? _modelSunPixel : pixel);
            D3D11.SetPicture(_context, 0, PictureOf(model.Pictures.GetValueOrDefault(part.Colours), true, _white));
            D3D11.SetPicture(_context, 1, PictureOf(model.Pictures.GetValueOrDefault(part.Bumps), false, _even));
            if (pixel == _modelPixel) D3D11.SetRasterizer(_context, part.IsTwoSided ? _both : _front);
            draw(part);
        }
    }

    // where its bones are now, on the graphics card
    private void Pose(SceneModel body)
    {
        var bones = body.Model.File.Bones.Count;
        if (!_bodies.TryGetValue(body, out var buffer)) _bodies[body] = buffer = D3D11.CreateBuffer<Matrix4x4>(_device, new Matrix4x4[Math.Max(1, bones)], D3D11.BindConstants, D3D11.UsageDefault);
        D3D11.Update(_context, buffer, body.Pose());
    }

    private ModelParts PartsOf(LoadedModel model)
    {
        if (!_models.TryGetValue(model, out var parts)) _models[model] = parts = new ModelParts(_device, model);
        parts.Used = _frame;
        return parts;
    }

    private IntPtr PictureOf(ModelPicture? picture, bool isLight, IntPtr without) => picture is not null && _pictures!.Of(picture, isLight) is var view && view != IntPtr.Zero ? view : without;

    // what hasn't been drawn for a while
    private void GiveBack()
    {
        foreach (var (model, parts) in _models.Where(x => _frame - x.Value.Used > Kept).ToArray())
        {
            parts.Dispose();
            _models.Remove(model);
        }

        _pictures!.GiveBack(Kept);
    }

    #endregion

    #region Effects

    private void DrawEffects(Scene scene, SceneCamera camera, float aspect)
    {
        SceneEffect[] effects = [.. scene.Effects.Now.Where(x => x.IsShown)];
        if (effects.Length == 0) return;

        // what's drawn so far is what distorting effects bend, and its depth is what they fade out into. Their colours are
        // added up as they look on the screen, as on a flat canvas
        TakePicture();
        _effects.DrawScene(_canvasDevice!, effects, camera, aspect, _plainView, _depthView, _flat, _farSeen, (int) _width, (int) _height);
    }

    // what's drawn so far as a plain picture, and its depth as another
    private void TakePicture()
    {
        D3D11.Resolve(_context, _flat, _color, D3D11.FormatBgra8Screen);
        D3D11.SetTarget(_context, _farView, IntPtr.Zero, _width, _height);
        D3D11.SetLayout(_context, IntPtr.Zero);
        D3D11.SetShaders(_context, _coverVertex, _depthPixel);
        D3D11.SetRasterizer(_context, _both);
        D3D11.SetPicture(_context, 0, _depthSeen);
        D3D11.Draw(_context, 3);
        D3D11.SetPicture(_context, 0, IntPtr.Zero);
    }

    #endregion

    #region Water

    private void DrawWaters(Scene scene, SceneCamera camera, Matrix4x4 view, double seconds, Sight eye)
    {
        var all = scene.Waters.Now;
        foreach (var gone in _waters.Keys.Except(all).ToArray())
        {
            _waters[gone].Dispose();
            _waters.Remove(gone);
        }

        List<(WaterParts Parts, WaterShown Water, WaterParts.Place Place, WaterBody Body)> seen = [];
        Matrix4x4.Invert(view, out var back);
        var toEye = camera.ToEye;
        var south = new Vector2(toEye.X, toEye.Y);
        foreach (var water in all)
        {
            // one that's out of view still dries and moves on
            if (!water.IsShown || water.Water.Shown(seconds) is not { } shown) continue;

            var (tiles, at) = (1 / water.PixelsPerTile, water.At);
            WaterBody[] bodies = [.. shown.Bodies.Where(x => eye.Sees(at + new Vector3(x.Box.X * tiles, -x.Box.W * tiles / water.Flat, x.Level * water.TilesPerLevel), at + new Vector3(x.Box.Z * tiles, -x.Box.Y * tiles / water.Flat, x.WetTo * water.TilesPerLevel), 0))];
            if (bodies.Length == 0) continue;

            if (!_waters.TryGetValue(water, out var parts)) _waters[water] = parts = new WaterParts(_device);
            var shift = new Vector2(at.X, -at.Y * water.Flat) * water.PixelsPerTile;
            parts.Update(_context, shown, shift, _height / camera.Tall * tiles);
            var place = new WaterParts.Place(view, back, new Vector4(at, water.TilesPerLevel), default, new Vector4(shown.Size, shown.WaveColumns * WaterWaves.Cell, shown.WaveRows * WaterWaves.Cell), shift, new Vector2(_width, _height),
                south.LengthSquared() > 0.0001f ? Vector2.Normalize(south) : Vector2.Zero, water.Flat, tiles, 0, 0, 0, water.IsFloorSeen ? 1 : 0);
            seen.AddRange(bodies.Select(x => (parts, shown, place with { Box = x.Box, SurfaceLevel = x.Level, Body = x.Number }, x)));
        }

        if (seen.Count == 0) return;

        TakePicture();

        // its colours are worked out as they look on the screen, as on a flat canvas
        D3D11.SetTarget(_context, _plainView, _depthView, _width, _height);
        D3D11.SetLayout(_context, IntPtr.Zero);
        D3D11.SetRasterizer(_context, _both);
        D3D11.SetPicture(_context, 0, _flatSeen);
        D3D11.SetPicture(_context, 1, _farSeen);
        D3D11.SetSampler(_context, 0, _smooth);
        D3D11.SetConstants(_context, 1, _waterNumbers);

        // what it left behind first, as far as it's still wet
        D3D11.SetShaders(_context, _coverVertex, _wetPixel);
        foreach (var (parts, water, place, body) in seen)
        {
            if (water.Wet is null || body.WetTo <= body.Level) continue;

            parts.Set(_context);
            foreach (var mark in new[] { Solid, Marked, Prop })
            {
                D3D11.SetDepthState(_context, _onlyMarked, mark);
                D3D11.Update<WaterParts.Place>(_context, _waterNumbers, [place with { IsProp = mark == Solid ? 0 : 1 }]);
                D3D11.Draw(_context, 3);
            }
        }

        D3D11.SetShaders(_context, _waterVertex, _waterPixel);
        D3D11.SetDepthState(_context, _deep, Solid);
        foreach (var (parts, _, place, _) in seen)
        {
            parts.Set(_context);
            D3D11.Update<WaterParts.Place>(_context, _waterNumbers, [place]);
            D3D11.Draw(_context, 6);
        }

        D3D11.SetPicture(_context, 0, IntPtr.Zero);
        D3D11.SetPicture(_context, 1, IntPtr.Zero);
        D3D11.SetConstants(_context, 1, _frameNumbers);
    }

    #endregion

    #region Resources

    // everything made for one device, again if it was lost and remade
    private void EnsureDevice(CanvasDevice device)
    {
        if (_context1 != IntPtr.Zero && ReferenceEquals(device, _canvasDevice)) return;

        ReleaseAll();
        _canvasDevice = device;
        _device = Direct3DInterop.GetDxgiInterface(device, Direct3DInterop.Device1);
        if (_device == IntPtr.Zero) throw new InvalidOperationException("A 3D scene needs Direct3D 11.1.");

        _context = D3D11.GetImmediateContext(_device);
        _context1 = D3D11.GetContext1(_context);
        _state = D3D11.CreateContextState(_device);

        D3D11.Element[] model =
        [
            new("POSITION", D3D11.FormatFloat3, 0), new("NORMAL", D3D11.FormatFloat3, 12), new("TANGENT", D3D11.FormatFloat4, 24), new("TEXCOORD", D3D11.FormatFloat2, 40)
        ];
        (_bodyVertex, _bodyLayout) = Vertex("BodyVertex", [.. model, new("WEIGHTS", D3D11.FormatFloat4, 48), new("BONES", D3D11.FormatBytes4, 64)]);
        (_propVertex, _propLayout) = Vertex("PropVertex", [.. model, new("EAST", D3D11.FormatFloat4, 0, true), new("NORTH", D3D11.FormatFloat4, 16, true), new("UP", D3D11.FormatFloat4, 32, true), new("TINT", D3D11.FormatFloat4, 48, true)]);
        (_landVertex, _landLayout) = Vertex("LandVertex", [new("POSITION", D3D11.FormatFloat3, 0), new("NORMAL", D3D11.FormatFloat3, 12), new("BORROWED", D3D11.FormatFloat2, 24)]);
        (_bodySun, _bodyLine, _bodyHidden) = (VertexOnly("BodySunVertex"), VertexOnly("BodyLineVertex"), VertexOnly("BodyHiddenVertex"));
        (_bodyHiddenLine, _bodyHiddenEdge) = (VertexOnly("BodyHiddenLineVertex"), VertexOnly("BodyHiddenEdgeVertex"));
        (_propSun, _propLine, _landSun) = (VertexOnly("PropSunVertex"), VertexOnly("PropLineVertex"), VertexOnly("LandSunVertex"));
        (_modelPixel, _modelSunPixel, _linePixel) = (Pixel("ModelPixel"), Pixel("ModelSunPixel"), Pixel("LinePixel"));
        (_hiddenLinePixel, _hiddenEdgePixel, _landPixel) = (Pixel("HiddenLinePixel"), Pixel("HiddenEdgePixel"), Pixel("LandPixel"));
        (_coverVertex, _depthPixel) = (VertexOnly("CoverVertex"), Pixel("DepthPixel"));
        (_waterVertex, _waterPixel, _wetPixel) = (VertexOnly("WaterVertex"), Pixel("WaterPixel"), Pixel("WetPixel"));

        MakeLights();
        MakeCards();

        _frameNumbers = Numbers<Frame>();
        _partNumbers = Numbers<PartNumbers>();
        _landNumbers = Numbers<TerrainParts.Constants>();
        _laidNumbers = Numbers<Laid>();
        _waterNumbers = Numbers<WaterParts.Place>();
        (_front, _back, _both) = (D3D11.CreateRasterizer(_device, D3D11.CullBack), D3D11.CreateRasterizer(_device, D3D11.CullFront), D3D11.CreateRasterizer(_device, D3D11.CullNone));
        _deep = D3D11.CreateDepthState(_device, true, D3D11.CompareLessEqual, D3D11.CompareAlways);
        _hidden = D3D11.CreateDepthState(_device, false, D3D11.CompareGreater, D3D11.CompareAlways);
        _aroundHidden = D3D11.CreateDepthState(_device, false, D3D11.CompareGreater, D3D11.CompareNotEqual);
        _onlyMarked = D3D11.CreateDepthState(_device, false, D3D11.CompareAlways, D3D11.CompareEqual);
        _smooth = D3D11.CreateSampler(_device, D3D11.AddressClamp, true);
        _seeThrough = D3D11.CreateBlend(_device, D3D11.BlendSourceAlpha, D3D11.BlendInverseSourceAlpha);
        _noColor = D3D11.CreateNoColor(_device);
        (_clamp, _wrap, _shadow) = (D3D11.CreateAnisotropicSampler(_device, D3D11.AddressClamp), D3D11.CreateAnisotropicSampler(_device, D3D11.AddressWrap), D3D11.CreateShadowSampler(_device));

        _sunDepth = D3D11.CreateTexture(_device, new D3D11.TextureDesc { Width = SunSize, Height = SunSize, MipLevels = 1, ArraySize = 1, SampleCount = 1, Format = D3D11.FormatAny32, BindFlags = D3D11.BindDepth | D3D11.BindShaderResource });
        _sunView = D3D11.CreateDepthView(_device, _sunDepth, D3D11.FormatDepth32);
        _sunSeen = D3D11.CreateShaderResourceView(_device, _sunDepth, D3D11.FormatFloat1);
        _white = TerrainParts.CreatePicture(_device, _context, null);
        _whites = TerrainParts.CreatePictures(_device, _context, [], D3D11.FormatRgba8);
        _pictures = new ScenePictures(_device);
        _even = TerrainParts.CreatePicture(_device, _context, new TerrainImage(1, 1, [128, 128, 255, 255]));
        return;

        (IntPtr Shader, IntPtr Layout) Vertex(string name, D3D11.Element[] elements)
        {
            var code = TerrainRenderer.LoadShader("Scene" + name);
            return (D3D11.CreateVertexShader(_device, code), D3D11.CreateLayout(_device, code, elements));
        }

        IntPtr Numbers<T>() where T : unmanaged => D3D11.CreateBuffer<T>(_device, [default], D3D11.BindConstants, D3D11.UsageDefault);
    }

    private IntPtr VertexOnly(string name) => D3D11.CreateVertexShader(_device, TerrainRenderer.LoadShader("Scene" + name));

    private IntPtr Pixel(string name) => D3D11.CreatePixelShader(_device, TerrainRenderer.LoadShader("Scene" + name));

    // what it draws on, the size of the picture it's for
    private void EnsurePicture(uint width, uint height)
    {
        if (_flat != IntPtr.Zero && width == _width && height == _height) return;

        ReleasePicture();
        (_width, _height) = (width, height);
        _samples = D3D11.CanSmooth(_device, D3D11.FormatBgra8Screen, 8) && D3D11.CanSmooth(_device, D3D11.FormatDepth32Stencil8, 8) ? 8u : 4;
        var desc = new D3D11.TextureDesc { Width = width, Height = height, MipLevels = 1, ArraySize = 1, SampleCount = _samples, Format = D3D11.FormatBgra8Any, BindFlags = D3D11.BindRenderTarget };
        _color = D3D11.CreateTexture(_device, desc);
        _colorView = D3D11.CreateRenderTargetView(_device, _color, D3D11.FormatBgra8Screen, true);
        _plainView = D3D11.CreateRenderTargetView(_device, _color, D3D11.FormatBgra8, true);
        _depth = D3D11.CreateTexture(_device, desc with { Format = D3D11.FormatDepth32Stencil8Any, BindFlags = D3D11.BindDepth | D3D11.BindShaderResource });
        _depthView = D3D11.CreateDepthView(_device, _depth, D3D11.FormatDepth32Stencil8, true);
        _depthRead = D3D11.CreateDepthView(_device, _depth, D3D11.FormatDepth32Stencil8, true, true);
        _depthSeen = D3D11.CreateShaderResourceView(_device, _depth, D3D11.FormatDepth32Seen, true);
        _far = D3D11.CreateTexture(_device, desc with { SampleCount = 1, Format = D3D11.FormatFloat1, BindFlags = D3D11.BindRenderTarget | D3D11.BindShaderResource });
        _farView = D3D11.CreateRenderTargetView(_device, _far);
        _farSeen = D3D11.CreateShaderResourceView(_device, _far);
        _flat = D3D11.CreateTexture(_device, desc with { SampleCount = 1, BindFlags = D3D11.BindRenderTarget | D3D11.BindShaderResource });
        _flatSeen = D3D11.CreateShaderResourceView(_device, _flat, D3D11.FormatBgra8);
    }

    private void ReleasePicture()
    {
        D3D11.Release(ref _farSeen);
        D3D11.Release(ref _farView);
        D3D11.Release(ref _far);
        D3D11.Release(ref _flatSeen);
        D3D11.Release(ref _flat);
        D3D11.Release(ref _depthSeen);
        D3D11.Release(ref _depthRead);
        D3D11.Release(ref _depthView);
        D3D11.Release(ref _depth);
        D3D11.Release(ref _plainView);
        D3D11.Release(ref _colorView);
        D3D11.Release(ref _color);
    }

    private void ReleaseAll()
    {
        ReleasePicture();
        ReleaseLights();
        ReleaseCards();
        foreach (var land in _lands.Values) land.Dispose();
        _lands.Clear();
        foreach (var model in _models.Values) model.Dispose();
        _models.Clear();
        foreach (var buffer in _bodies.Values)
        {
            var one = buffer;
            D3D11.Release(ref one);
        }

        _bodies.Clear();
        foreach (var water in _waters.Values) water.Dispose();
        _waters.Clear();
        _pictures?.Clear();
        _pictures = null;
        _copyRoom = 0;
        D3D11.Release(ref _copies);
        D3D11.Release(ref _white);
        D3D11.Release(ref _even);
        D3D11.Release(ref _whites);
        D3D11.Release(ref _sunSeen);
        D3D11.Release(ref _sunView);
        D3D11.Release(ref _sunDepth);
        D3D11.Release(ref _smooth);
        D3D11.Release(ref _shadow);
        D3D11.Release(ref _wrap);
        D3D11.Release(ref _clamp);
        D3D11.Release(ref _noColor);
        D3D11.Release(ref _seeThrough);
        D3D11.Release(ref _aroundHidden);
        D3D11.Release(ref _hidden);
        D3D11.Release(ref _onlyMarked);
        D3D11.Release(ref _deep);
        D3D11.Release(ref _both);
        D3D11.Release(ref _back);
        D3D11.Release(ref _front);
        D3D11.Release(ref _waterNumbers);
        D3D11.Release(ref _laidNumbers);
        D3D11.Release(ref _landNumbers);
        D3D11.Release(ref _partNumbers);
        D3D11.Release(ref _frameNumbers);
        D3D11.Release(ref _wetPixel);
        D3D11.Release(ref _waterPixel);
        D3D11.Release(ref _waterVertex);
        D3D11.Release(ref _depthPixel);
        D3D11.Release(ref _coverVertex);
        D3D11.Release(ref _landPixel);
        D3D11.Release(ref _hiddenEdgePixel);
        D3D11.Release(ref _hiddenLinePixel);
        D3D11.Release(ref _linePixel);
        D3D11.Release(ref _modelSunPixel);
        D3D11.Release(ref _modelPixel);
        D3D11.Release(ref _landSun);
        D3D11.Release(ref _landVertex);
        D3D11.Release(ref _propLine);
        D3D11.Release(ref _propSun);
        D3D11.Release(ref _propVertex);
        D3D11.Release(ref _bodyHiddenEdge);
        D3D11.Release(ref _bodyHiddenLine);
        D3D11.Release(ref _bodyHidden);
        D3D11.Release(ref _bodyLine);
        D3D11.Release(ref _bodySun);
        D3D11.Release(ref _bodyVertex);
        D3D11.Release(ref _landLayout);
        D3D11.Release(ref _propLayout);
        D3D11.Release(ref _bodyLayout);
        D3D11.Release(ref _state);
        D3D11.Release(ref _context1);
        if (_context != IntPtr.Zero) D3D11.Flush(_context);
        D3D11.Release(ref _context);
        D3D11.Release(ref _device);
        _canvasDevice = null;
    }

    // it can draw again afterwards: everything is made afresh
    public void Dispose()
    {
        _effects.Dispose();
        LeavePictures();
        if (_canvasDevice is null) return;

        using (_canvasDevice.Lock()) ReleaseAll();
    }

    #endregion
}
