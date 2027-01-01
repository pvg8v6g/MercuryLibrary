using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;
using MercuryLibrary.Effekseer;
using MercuryLibrary.TerrainComponents;
using Microsoft.Graphics.Canvas;

namespace MercuryLibrary.SceneComponents;

/// <summary>
/// Draws a <see cref="Scene"/> with Direct3D 11 on Win2D's own device, onto a picture of Win2D's. Everything in it shares
/// one depth, Effekseer's effects as well. A canvas with a <see cref="ScenePicture"/> has its own; make one to draw a scene
/// into a picture of yours. Use one from one thread at a time, and for one scene: it keeps what that scene needs.
/// </summary>
public sealed class SceneRenderer : IDisposable
{
    #region Constants

    private const uint SunSize = 4096;

    // what hasn't been in the scene for this many frames is given back
    private const long Kept = 1800;

    // the marks in the stencil: nobody gets a line for being behind something marked as thin, or behind the body itself
    private const uint Solid = 0;
    private const uint Marked = 1;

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
    private record struct PartNumbers(Vector4 Colour, float HoleAt, Vector3 Unused);

    [StructLayout(LayoutKind.Sequential)]
    private record struct Laid(Vector3 At, float TilesPerPixel);

    // one of many props that look the same, as the shader takes it
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Copy(Vector3 At, float Size, Quaternion Turn, Vector4 Tint);

    // props drawn in one go: how many there are for the sun and for the camera, one after the other in the copies
    private readonly record struct Group(LoadedModel Model, IReadOnlyCollection<string> HiddenParts, bool IsThin, uint First, uint ForSun, uint ForEye);

    #endregion

    #region Fields

    private CanvasDevice? _canvasDevice;
    private IntPtr _device, _context, _context1, _state;

    private IntPtr _bodyLayout, _propLayout, _landLayout;
    private IntPtr _bodyVertex, _bodySun, _bodyLine, _bodyHidden, _bodyHiddenLine, _bodyHiddenEdge, _propVertex, _propSun, _propLine, _landVertex, _landSun;
    private IntPtr _modelPixel, _modelSunPixel, _linePixel, _hiddenLinePixel, _hiddenEdgePixel, _landPixel;
    private IntPtr _frameNumbers, _partNumbers, _landNumbers, _laidNumbers;
    private IntPtr _front, _back, _both;
    private IntPtr _deep, _hidden, _aroundHidden;
    private IntPtr _seeThrough;
    private IntPtr _clamp, _wrap, _shadow;
    private IntPtr _sunDepth, _sunView, _sunSeen;

    private uint _width, _height, _samples;
    private IntPtr _color, _colorView, _plainView, _depth, _depthView, _flat;

    private IntPtr _copies;
    private int _copyRoom;
    private IntPtr _white, _even;
    private readonly Dictionary<LoadedModel, ModelParts> _models = [];
    private readonly Dictionary<TerrainImage, IntPtr> _pictures = [];
    private readonly Dictionary<SceneModel, IntPtr> _bodies = [];
    private readonly Dictionary<SceneLand, TerrainParts> _lands = [];
    private readonly EffekseerRenderer _effects = new();
    private long _frame;

    #endregion

    #region Drawing

    /// <summary>Draws the scene over all of a picture. Seconds only go up, and move the effects on.</summary>
    public void Draw(CanvasDevice device, CanvasRenderTarget target, Scene scene, double seconds)
    {
        _effects.BeginFrame(device, seconds);
        using (device.Lock())
        {
            EnsureDevice(device);

            // from here on the state is our own, so nothing Win2D set is changed
            var previous = D3D11.SwapState(_context1, _state);
            try
            {
                var size = target.SizeInPixels;
                EnsurePicture(size.Width, size.Height);
                Draw(scene);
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
        }

        _effects.EndFrame(device);
    }

    private void Draw(Scene scene)
    {
        _frame++;
        var (camera, sun) = (scene.Camera, scene.Sun);
        var aspect = (float) _width / _height;
        var view = camera.ViewLens(aspect);
        var (sunView, toSun) = SunView(camera, sun, aspect);
        var frame = new Frame
        {
            View = view, Sun = sunView, ToSun = new Vector4(toSun, 1), ToEye = new Vector4(camera.ToEye, 0),
            Screen = new Vector4(_width, _height, scene.LineWidth > 0 ? MathF.Max(1, scene.LineWidth * _height / camera.Tall) : 0, scene.Bumpiness),
            InShade = new Vector4(sun.InShade, 1f / SunSize)
        };

        // who's where. Whoever's shadow falls into view counts as well
        var (eyeSees, sunSees) = (new Sight(view), new Sight(sunView));
        SceneLand[] lands = [.. scene.Lands.Now.Where(x => x is { IsShown: true, Heights: not null })];
        List<SceneModel> bodies = [], props = [];
        foreach (var model in scene.Models.Now)
        {
            if (!model.IsShown) continue;

            if (model.IsSeenThrough || model.Motions.Count > 0) bodies.Add(model);
            else props.Add(model);
        }

        var groups = Gather(props, eyeSees, sunSees, sun.HasShadows);
        SceneModel[] forSun = sun.HasShadows ? [.. bodies.Where(x => x.HasShadow && Sees(sunSees, x))] : [];
        SceneModel[] forEye = [.. bodies.Where(x => Sees(eyeSees, x))];
        foreach (var body in forSun.Union(forEye)) Pose(body);

        foreach (var gone in _lands.Keys.Except(lands).ToArray())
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
            DrawLands(lands, true);
            D3D11.SetRasterizer(_context, _both);
            foreach (var body in forSun) DrawBody(body, _bodySun, IntPtr.Zero, true);
            foreach (var group in groups) DrawProps(group, _propSun, IntPtr.Zero, true);
        }

        // and what we see
        D3D11.SetTarget(_context, _colorView, _depthView, _width, _height);
        D3D11.ClearColor(_context, _colorView, Linear(scene.Sky));
        D3D11.ClearDepth(_context, _depthView);
        D3D11.SetPicture(_context, 8, _sunSeen);
        DrawLands(lands, false);
        foreach (var group in groups)
        {
            D3D11.SetDepthState(_context, _deep, group.IsThin ? Marked : Solid);
            D3D11.SetRasterizer(_context, _front);
            DrawProps(group, _propVertex, _modelPixel, false);
            if (frame.Screen.Z <= 0) continue;

            D3D11.SetRasterizer(_context, _back);
            DrawProps(group, _propLine, _linePixel, false);
        }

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

        DrawEffects(scene, camera, aspect);
        D3D11.Resolve(_context, _flat, _color, D3D11.FormatBgra8Screen);
        if (_frame % 600 == 0) GiveBack();
    }

    // the sun's picture covers everything in view, and moves in whole pixels so that the shadows' edges stay still
    private static (Matrix4x4 View, Vector3 To) SunView(SceneCamera camera, SceneSun sun, float aspect)
    {
        var to = Vector3.Normalize(sun.To);
        var wide = Math.Clamp(MathF.Max(camera.Tall * aspect, camera.Tall * 2) + 5, 6, 60);
        var turned = Matrix4x4.CreateLookAt(to, Vector3.Zero, MathF.Abs(to.Z) > 0.999f ? Vector3.UnitY : Vector3.UnitZ);
        var (middle, pixel) = (Vector3.Transform(camera.Middle, turned), wide / SunSize);
        return (turned * Matrix4x4.CreateTranslation(-MathF.Round(middle.X / pixel) * pixel, -MathF.Round(middle.Y / pixel) * pixel, -middle.Z - 40) * Matrix4x4.CreateOrthographic(wide, wide, 1, 80), to);
    }

    private static Vector4 Linear(Vector4 colour)
    {
        static float One(float x) => x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f);
        return new Vector4(One(colour.X), One(colour.Y), One(colour.Z), colour.W);
    }

    #endregion

    #region Land

    private void DrawLands(SceneLand[] lands, bool isForSun)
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
            if (!_lands.TryGetValue(land, out var parts)) _lands[land] = parts = new TerrainParts(_device, _context);
            var heights = land.Heights!;
            parts.Ensure(heights, land.Ground, null, land.Detail?.Picture, land.Rock);
            if (!parts.HasLand) continue;

            D3D11.Update<Laid>(_context, _laidNumbers, [new Laid(land.At, 1 / land.PixelsPerTile)]);
            if (isForSun)
            {
                parts.DrawShape();
                continue;
            }

            D3D11.Update(_context, _landNumbers, [TerrainParts.ConstantsFor(heights, new TerrainFrame(0, 0, 96, heights, land.Ground, 0, land.Shading, default, default, null, default, land.IsGroundTilted, land.Rock, land.Detail, true))]);
            parts.Draw(_clamp, _wrap, false);
        }
    }

    #endregion

    #region Models

    // what a camera sees, for leaving out what it doesn't
    private readonly struct Sight(Matrix4x4 m)
    {
        private readonly Plane _left = Side(m, m.M11, m.M21, m.M31, m.M41), _right = Side(m, -m.M11, -m.M21, -m.M31, -m.M41),
            _low = Side(m, m.M12, m.M22, m.M32, m.M42), _high = Side(m, -m.M12, -m.M22, -m.M32, -m.M42);

        public bool Sees(Vector3 middle, float reach) =>
            Plane.DotCoordinate(_left, middle) > -reach && Plane.DotCoordinate(_right, middle) > -reach && Plane.DotCoordinate(_low, middle) > -reach && Plane.DotCoordinate(_high, middle) > -reach;

        private static Plane Side(Matrix4x4 m, float x, float y, float z, float w) => Plane.Normalize(new Plane(m.M14 + x, m.M24 + y, m.M34 + z, m.M44 + w));
    }

    // a motion can reach further than the model does at rest
    private static bool Sees(Sight sight, SceneModel model) =>
        sight.Sees(Vector3.Transform(model.Model.Middle, model.InWorld), model.Model.Reach * model.Size * (model.Motions.Count > 0 ? 1.6f : 1));

    // props that look the same, drawn in one go, with where each one stands put on the graphics card
    private List<Group> Gather(List<SceneModel> props, Sight eye, Sight sun, bool hasShadows)
    {
        var groups = new List<Group>();
        var copies = new List<Copy>(props.Count);
        foreach (var same in props.GroupBy(x => (x.Model, x.HiddenParts, x.IsThin)))
        {
            var first = (uint) copies.Count;
            if (hasShadows) copies.AddRange(same.Where(x => x.HasShadow && Sees(sun, x)).Select(Copied));
            var forSun = (uint) copies.Count - first;
            copies.AddRange(same.Where(x => Sees(eye, x)).Select(Copied));
            var forEye = (uint) copies.Count - first - forSun;
            if (forSun + forEye > 0) groups.Add(new Group(same.Key.Model, same.Key.HiddenParts, same.Key.IsThin, first, forSun, forEye));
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

        static Copy Copied(SceneModel x) => new(x.At, x.Size, x.Turn, new Vector4(x.Tint, 1));
    }

    private void DrawProps(Group group, IntPtr vertex, IntPtr pixel, bool isForSun)
    {
        var count = isForSun ? group.ForSun : group.ForEye;
        if (count == 0) return;

        var model = PartsOf(group.Model);
        D3D11.SetLayout(_context, _propLayout);
        D3D11.SetPoints(_context, 1, _copies, (uint) Marshal.SizeOf<Copy>());
        DrawParts(model, group.HiddenParts, vertex, pixel, isForSun, Vector3.One, x => D3D11.DrawCopies(_context, (uint) x.CornerCount, (uint) x.FirstCorner, count, isForSun ? group.First : group.First + group.ForSun));
    }

    // as it's seen, with the line around it
    private void DrawWhole(SceneModel body, bool isLined)
    {
        D3D11.SetDepthState(_context, _deep, body.IsThin ? Marked : Solid);
        D3D11.SetRasterizer(_context, _front);
        DrawBody(body, _bodyVertex, _modelPixel, false);
        if (!isLined) return;

        D3D11.SetRasterizer(_context, _back);
        DrawBody(body, _bodyLine, _linePixel, false);
    }

    private void DrawBody(SceneModel body, IntPtr vertex, IntPtr pixel, bool isForSun)
    {
        D3D11.SetLayout(_context, _bodyLayout);
        D3D11.SetConstants(_context, 2, _bodies[body]);
        DrawParts(PartsOf(body.Model), body.HiddenParts, vertex, pixel, isForSun, body.Tint, x => D3D11.DrawIndexed(_context, (uint) x.CornerCount, (uint) x.FirstCorner));
    }

    private void DrawParts(ModelParts model, IReadOnlyCollection<string> hidden, IntPtr vertex, IntPtr pixel, bool isForSun, Vector3 tint, Action<ModelPart> draw)
    {
        model.Set(_context);
        D3D11.SetSampler(_context, 0, _wrap);
        D3D11.SetConstants(_context, 3, _partNumbers);
        foreach (var part in model.Parts)
        {
            if (hidden.Count > 0 && hidden.Contains(part.Made.Name)) continue;

            D3D11.Update<PartNumbers>(_context, _partNumbers, [new PartNumbers(part.Made.Colour * new Vector4(tint, 1), part.Made.HasHoles ? 0.5f : -1, default)]);
            D3D11.SetShaders(_context, vertex, isForSun && part.Made.HasHoles ? _modelSunPixel : pixel);
            D3D11.SetPicture(_context, 0, part.Colours);
            D3D11.SetPicture(_context, 1, part.Bumps);
            if (pixel == _modelPixel) D3D11.SetRasterizer(_context, part.Made.IsTwoSided ? _both : _front);
            draw(part.Made);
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
        if (!_models.TryGetValue(model, out var parts)) _models[model] = parts = new ModelParts(_device, model, PictureOf);
        parts.Used = _frame;
        return parts;
    }

    private IntPtr PictureOf(TerrainImage? picture, bool isColour)
    {
        if (picture is null) return isColour ? _white : _even;

        if (!_pictures.TryGetValue(picture, out var view)) _pictures[picture] = view = TerrainParts.CreatePicture(_device, _context, picture, isColour ? D3D11.FormatRgba8Screen : D3D11.FormatRgba8);
        return view;
    }

    // what hasn't been drawn for a while
    private void GiveBack()
    {
        foreach (var (model, parts) in _models.Where(x => _frame - x.Value.Used > Kept).ToArray())
        {
            parts.Dispose();
            _models.Remove(model);
        }

        var used = _models.Keys.SelectMany(x => x.Pictures.Values).ToHashSet();
        foreach (var picture in _pictures.Keys.Where(x => !used.Contains(x)).ToArray())
        {
            var view = _pictures[picture];
            D3D11.Release(ref view);
            _pictures.Remove(picture);
        }
    }

    #endregion

    #region Effects

    private void DrawEffects(Scene scene, SceneCamera camera, float aspect)
    {
        SceneEffect[] effects = [.. scene.Effects.Now.Where(x => x.IsShown)];
        if (effects.Length == 0) return;

        // what's drawn so far is what distorting effects bend. Their colours are added up as they look on the screen, as
        // on a flat canvas
        D3D11.Resolve(_context, _flat, _color, D3D11.FormatBgra8Screen);
        _effects.DrawScene(_canvasDevice!, effects, camera, aspect, _plainView, _depthView, _flat, (int) _width, (int) _height);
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
        (_propVertex, _propLayout) = Vertex("PropVertex", [.. model, new("PLACE", D3D11.FormatFloat4, 0, true), new("TURN", D3D11.FormatFloat4, 16, true), new("TINT", D3D11.FormatFloat4, 32, true)]);
        (_landVertex, _landLayout) = Vertex("LandVertex", [new("POSITION", D3D11.FormatFloat3, 0), new("NORMAL", D3D11.FormatFloat3, 12), new("BORROWED", D3D11.FormatFloat2, 24)]);
        (_bodySun, _bodyLine, _bodyHidden) = (Only("BodySunVertex"), Only("BodyLineVertex"), Only("BodyHiddenVertex"));
        (_bodyHiddenLine, _bodyHiddenEdge) = (Only("BodyHiddenLineVertex"), Only("BodyHiddenEdgeVertex"));
        (_propSun, _propLine, _landSun) = (Only("PropSunVertex"), Only("PropLineVertex"), Only("LandSunVertex"));
        (_modelPixel, _modelSunPixel, _linePixel) = (Pixel("ModelPixel"), Pixel("ModelSunPixel"), Pixel("LinePixel"));
        (_hiddenLinePixel, _hiddenEdgePixel, _landPixel) = (Pixel("HiddenLinePixel"), Pixel("HiddenEdgePixel"), Pixel("LandPixel"));

        _frameNumbers = Numbers<Frame>();
        _partNumbers = Numbers<PartNumbers>();
        _landNumbers = Numbers<TerrainParts.Constants>();
        _laidNumbers = Numbers<Laid>();
        (_front, _back, _both) = (D3D11.CreateRasterizer(_device, D3D11.CullBack), D3D11.CreateRasterizer(_device, D3D11.CullFront), D3D11.CreateRasterizer(_device, D3D11.CullNone));
        _deep = D3D11.CreateDepthState(_device, true, D3D11.CompareLessEqual, D3D11.CompareAlways);
        _hidden = D3D11.CreateDepthState(_device, false, D3D11.CompareGreater, D3D11.CompareAlways);
        _aroundHidden = D3D11.CreateDepthState(_device, false, D3D11.CompareGreater, D3D11.CompareNotEqual);
        _seeThrough = D3D11.CreateBlend(_device, D3D11.BlendSourceAlpha, D3D11.BlendInverseSourceAlpha);
        (_clamp, _wrap, _shadow) = (D3D11.CreateAnisotropicSampler(_device, D3D11.AddressClamp), D3D11.CreateAnisotropicSampler(_device, D3D11.AddressWrap), D3D11.CreateShadowSampler(_device));

        _sunDepth = D3D11.CreateTexture(_device, new D3D11.TextureDesc { Width = SunSize, Height = SunSize, MipLevels = 1, ArraySize = 1, SampleCount = 1, Format = D3D11.FormatAny32, BindFlags = D3D11.BindDepth | D3D11.BindShaderResource });
        _sunView = D3D11.CreateDepthView(_device, _sunDepth, D3D11.FormatDepth32);
        _sunSeen = D3D11.CreateShaderResourceView(_device, _sunDepth, D3D11.FormatFloat1);
        _white = TerrainParts.CreatePicture(_device, _context, null);
        _even = TerrainParts.CreatePicture(_device, _context, new TerrainImage(1, 1, [128, 128, 255, 255]));
        return;

        (IntPtr Shader, IntPtr Layout) Vertex(string name, D3D11.Element[] elements)
        {
            var code = TerrainRenderer.LoadShader("Scene" + name);
            return (D3D11.CreateVertexShader(_device, code), D3D11.CreateLayout(_device, code, elements));
        }

        IntPtr Only(string name) => D3D11.CreateVertexShader(_device, TerrainRenderer.LoadShader("Scene" + name));

        IntPtr Pixel(string name) => D3D11.CreatePixelShader(_device, TerrainRenderer.LoadShader("Scene" + name));

        IntPtr Numbers<T>() where T : unmanaged => D3D11.CreateBuffer<T>(_device, [default], D3D11.BindConstants, D3D11.UsageDefault);
    }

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
        _depth = D3D11.CreateTexture(_device, desc with { Format = D3D11.FormatDepth32Stencil8, BindFlags = D3D11.BindDepth });
        _depthView = D3D11.CreateDepthView(_device, _depth);
        _flat = D3D11.CreateTexture(_device, desc with { SampleCount = 1, BindFlags = D3D11.BindRenderTarget | D3D11.BindShaderResource });
    }

    private void ReleasePicture()
    {
        D3D11.Release(ref _flat);
        D3D11.Release(ref _depthView);
        D3D11.Release(ref _depth);
        D3D11.Release(ref _plainView);
        D3D11.Release(ref _colorView);
        D3D11.Release(ref _color);
    }

    private void ReleaseAll()
    {
        ReleasePicture();
        foreach (var land in _lands.Values) land.Dispose();
        _lands.Clear();
        foreach (var model in _models.Values) model.Dispose();
        _models.Clear();
        foreach (var buffer in _bodies.Values.Concat(_pictures.Values))
        {
            var one = buffer;
            D3D11.Release(ref one);
        }

        _bodies.Clear();
        _pictures.Clear();
        _copyRoom = 0;
        D3D11.Release(ref _copies);
        D3D11.Release(ref _white);
        D3D11.Release(ref _even);
        D3D11.Release(ref _sunSeen);
        D3D11.Release(ref _sunView);
        D3D11.Release(ref _sunDepth);
        D3D11.Release(ref _shadow);
        D3D11.Release(ref _wrap);
        D3D11.Release(ref _clamp);
        D3D11.Release(ref _seeThrough);
        D3D11.Release(ref _aroundHidden);
        D3D11.Release(ref _hidden);
        D3D11.Release(ref _deep);
        D3D11.Release(ref _both);
        D3D11.Release(ref _back);
        D3D11.Release(ref _front);
        D3D11.Release(ref _laidNumbers);
        D3D11.Release(ref _landNumbers);
        D3D11.Release(ref _partNumbers);
        D3D11.Release(ref _frameNumbers);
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
        D3D11.Release(ref _context);
        D3D11.Release(ref _device);
        _canvasDevice = null;
    }

    // it can draw again afterwards: everything is made afresh
    public void Dispose()
    {
        _effects.Dispose();
        if (_canvasDevice is null) return;

        using (_canvasDevice.Lock()) ReleaseAll();
    }

    #endregion
}
