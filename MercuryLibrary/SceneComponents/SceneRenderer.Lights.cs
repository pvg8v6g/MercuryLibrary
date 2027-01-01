using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;

namespace MercuryLibrary.SceneComponents;

/// <summary>Night and lamps, over the finished picture (Shaders\SceneLight.hlsl), and the shadows that lamps cast.</summary>
public sealed partial class SceneRenderer
{
    #region Constants

    private const int MostLights = 64;

    // the ones nearest to the middle of the view cast shadows, each all around itself on the six sides of a cube
    private const int MostCasting = 8;
    private const uint CubeSize = 512;

    // the mark of pixels that hold more than one thing
    private const uint Edge = 8;

    #endregion

    #region Structures

    [StructLayout(LayoutKind.Sequential)]
    private record struct LightNumbers(Matrix4x4 Back, Vector4 ToEye, Vector4 Ambient, Vector4 Screen);

    [StructLayout(LayoutKind.Sequential)]
    private record struct LightShown(Vector4 At, Vector4 Colour, Vector4 Cone, Vector4 More);

    // a light that casts shadows in this frame, and what stands around it. Its cube is only drawn again when that changed
    private sealed record Casting(SceneLight Light, int Slot, Vector3 At, float Reach, SceneLand[] Lands, SceneModel[] Bodies, SceneModel[] Props, bool IsNew)
    {
        public float Near => MathF.Min(0.3f, Reach / 4);
    }

    #endregion

    #region Fields

    private readonly Dictionary<SceneLight, (int Slot, int Around)> _casting = [];
    private IntPtr _cubes, _cubesSeen;
    private IntPtr[] _cubeSides = [];
    private IntPtr _lightNumbers, _edgePixel, _lightPixel, _lightSamplePixel, _depthRead, _always, _notMarked, _lightBlend;

    #endregion

    #region Shadows

    // the lights to be seen, those in the middle first
    private static List<SceneLight> LightsIn(Scene scene, double seconds, Sight eye) =>
    [
        .. scene.Lights.Now.Where(x => x.IsShown && x.Light.BrightnessAt(seconds) * x.Light.Opacity > 0 && eye.Sees(x.At, x.Reach))
            .OrderBy(x => Vector3.Distance(x.At, scene.Camera.Middle) - x.Reach).Take(MostLights)
    ];

    private List<Casting> CastingOf(List<SceneLight> lights, SceneLand[] lands, List<SceneModel> bodies, List<SceneModel> props)
    {
        SceneLight[] chosen = [.. lights.Where(x => x.Light.CastsShadows).Take(MostCasting)];
        foreach (var gone in _casting.Keys.Except(chosen).ToArray()) _casting.Remove(gone);
        if (chosen.Length * 6 > _cubeSides.Length) MakeCubes((int) BitOperations.RoundUpToPowerOf2((uint) chosen.Length));
        var all = new List<Casting>();
        foreach (var light in chosen)
        {
            var (at, reach) = (light.At, light.Reach);
            SceneLand[] near = [.. lands.Where(x => IsNear(x.Box))];
            SceneModel[] moving = [.. bodies.Where(Casts)], standing = [.. props.Where(Casts)];
            var hash = new HashCode();
            hash.Add(at);
            hash.Add(reach);
            foreach (var land in near) hash.Add(RuntimeHelpers.GetHashCode(PartsOf(land).Shape(land, lands, true)));
            foreach (var land in near) hash.Add((land.At, land.HasStones));
            foreach (var model in standing) hash.Add((model.At, model.Turn, model.Size, RuntimeHelpers.GetHashCode(model.Model), RuntimeHelpers.GetHashCode(model.HiddenParts)));
            if (moving.Length > 0) hash.Add(_frame);
            var around = hash.ToHashCode();
            var isNew = !_casting.TryGetValue(light, out var before) || before.Around != around;
            var slot = _casting.ContainsKey(light) ? before.Slot : Enumerable.Range(0, MostCasting).First(x => _casting.Values.All(c => c.Slot != x));
            _casting[light] = (slot, around);
            all.Add(new Casting(light, slot, at, reach, near, moving, standing, isNew));
            continue;

            bool IsNear((Vector3 Low, Vector3 High) box) => Vector3.DistanceSquared(Vector3.Clamp(at, box.Low, box.High), at) < reach * reach;

            bool Casts(SceneModel x) => x is { HasShadow: true, Opacity: >= 1 } && !ReferenceEquals(x, light.Carrier) &&
                                        Vector3.Distance(Vector3.Transform(x.Model.Middle, x.InWorld), at) < reach + (x.Model.Reach * x.Size * (x.Motions.Count > 0 ? SceneModel.MostReach : 1));
        }

        return all;
    }

    private void DrawLightShadows(List<Casting> casting, List<Group> groups, SceneLand[] lands, Frame frame)
    {
        if (!casting.Any(x => x.IsNew)) return;

        D3D11.SetPicture(_context, 1, IntPtr.Zero);
        for (var i = 0; i < casting.Count; i++)
        {
            var light = casting[i];
            if (!light.IsNew) continue;

            for (var side = 0; side < 6; side++)
            {
                var view = Side(light.At, side, light.Near, light.Reach);
                var sight = new Sight(view);
                D3D11.Update<Frame>(_context, _frameNumbers, [frame with { Sun = view }]);
                D3D11.SetTarget(_context, IntPtr.Zero, _cubeSides[(light.Slot * 6) + side], CubeSize, CubeSize);
                D3D11.ClearDepth(_context, _cubeSides[(light.Slot * 6) + side]);
                D3D11.SetDepthState(_context, _deep, Solid);
                DrawLands([.. light.Lands.Where(x => sight.Sees(x, 0))], lands, true, sight, null);
                D3D11.SetRasterizer(_context, _both);
                foreach (var body in light.Bodies.Where(x => Sees(sight, x))) DrawBody(body, _bodySun, IntPtr.Zero, true);
                foreach (var group in groups) DrawProps(group, _propSun, IntPtr.Zero, true, group.ForLights[i].First, group.ForLights[i].Count);
            }
        }

        D3D11.Update<Frame>(_context, _frameNumbers, [frame]);
    }

    // one side of a cube as the graphics card numbers them, seen from its middle
    private static Matrix4x4 Side(Vector3 at, int side, float near, float far)
    {
        var (to, right, up) = side switch
        {
            0 => (Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY),
            1 => (-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY),
            2 => (Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ),
            3 => (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ),
            4 => (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY),
            _ => (-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY)
        };
        var deep = far / (far - near);
        return new Matrix4x4(
            right.X, up.X, to.X * deep, to.X,
            right.Y, up.Y, to.Y * deep, to.Y,
            right.Z, up.Z, to.Z * deep, to.Z,
            -Vector3.Dot(right, at), -Vector3.Dot(up, at), (-Vector3.Dot(to, at) - near) * deep, -Vector3.Dot(to, at));
    }

    private void MakeCubes(int count)
    {
        ReleaseCubes();
        _cubes = D3D11.CreateTexture(_device, new D3D11.TextureDesc
        {
            Width = CubeSize, Height = CubeSize, MipLevels = 1, ArraySize = (uint) count * 6, SampleCount = 1, Format = D3D11.FormatAny16, BindFlags = D3D11.BindDepth | D3D11.BindShaderResource, Misc = D3D11.MiscCube
        });
        _cubesSeen = D3D11.CreateCubesView(_device, _cubes, D3D11.FormatDepth16Seen, (uint) count);
        _cubeSides = [.. Enumerable.Range(0, count * 6).Select(x => D3D11.CreateDepthView(_device, _cubes, D3D11.FormatDepth16, (uint) x))];
    }

    private void ReleaseCubes()
    {
        foreach (var side in _cubeSides)
        {
            var one = side;
            D3D11.Release(ref one);
        }

        _cubeSides = [];
        _casting.Clear();
        D3D11.Release(ref _cubesSeen);
        D3D11.Release(ref _cubes);
    }

    #endregion

    #region Light

    // as on a flat canvas: everything times the darkness with all the lights in it, and a share of each light on top
    private void DrawLights(Scene scene, List<SceneLight> lights, SceneCamera camera, Matrix4x4 view, double seconds)
    {
        var darkness = scene.Darkness;
        if (darkness is null && lights.Count == 0) return;

        Matrix4x4.Invert(view, out var back);
        var ambient = darkness is null ? Vector3.One : new Vector3(darkness.Ambient.R, darkness.Ambient.G, darkness.Ambient.B) / 255;
        Span<byte> numbers = stackalloc byte[Unsafe.SizeOf<LightNumbers>() + (Unsafe.SizeOf<LightShown>() * MostLights)];
        numbers.Clear();
        MemoryMarshal.Write(numbers, new LightNumbers(back, new Vector4(camera.ToEye, 0), new Vector4(ambient, lights.Count), new Vector4(_width, _height, darkness?.Glow ?? 1, CubeSize)));
        var all = MemoryMarshal.Cast<byte, LightShown>(numbers[Unsafe.SizeOf<LightNumbers>()..]);
        for (var i = 0; i < lights.Count; i++)
        {
            var (light, at, reach) = (lights[i].Light, lights[i].At, lights[i].Reach);
            var bright = light.BrightnessAt(seconds) * light.Opacity / 255;
            var way = light.ConeDirection * MathF.PI / 180;
            var width = light.ConeWidth >= 360 ? -2 : MathF.Cos(Math.Clamp(light.ConeWidth, 1, 359) * MathF.PI / 360);
            all[i] = new LightShown(new Vector4(at, reach), new Vector4(light.Color.R * bright, light.Color.G * bright, light.Color.B * bright, Math.Clamp(light.Softness, 0, 1)),
                new Vector4(MathF.Cos(way), -MathF.Sin(way), width, Math.Clamp(light.Facing, 0, 1)),
                new Vector4(MathF.Max(light.FacingWrap, 0), _casting.TryGetValue(lights[i], out var cast) ? cast.Slot : -1, MathF.Min(0.3f, reach / 4), reach));
        }

        D3D11.Update<byte>(_context, _lightNumbers, numbers);
        D3D11.SetTarget(_context, _plainView, _depthRead, _width, _height);
        D3D11.SetLayout(_context, IntPtr.Zero);
        D3D11.SetRasterizer(_context, _both);
        D3D11.SetConstants(_context, 1, _lightNumbers);
        D3D11.SetPicture(_context, 0, _depthSeen);
        D3D11.SetPicture(_context, 1, _cubesSeen);

        // where a pixel holds more than one thing each of its samples gets its own light
        D3D11.SetDepthState(_context, _always, Edge);
        D3D11.SetShaders(_context, _coverVertex, _edgePixel);
        D3D11.Draw(_context, 3);
        D3D11.SetBlend(_context, _lightBlend);
        D3D11.SetDepthState(_context, _onlyMarked, Edge);
        D3D11.SetShaders(_context, _coverVertex, _lightSamplePixel);
        D3D11.Draw(_context, 3);
        D3D11.SetDepthState(_context, _notMarked, Edge);
        D3D11.SetShaders(_context, _coverVertex, _lightPixel);
        D3D11.Draw(_context, 3);
        D3D11.SetBlend(_context, IntPtr.Zero);
        D3D11.SetPicture(_context, 0, IntPtr.Zero);
        D3D11.SetPicture(_context, 1, IntPtr.Zero);
        D3D11.SetConstants(_context, 1, _frameNumbers);
    }

    private void MakeLights()
    {
        _lightNumbers = D3D11.CreateBuffer<byte>(_device, new byte[Unsafe.SizeOf<LightNumbers>() + (Unsafe.SizeOf<LightShown>() * MostLights)], D3D11.BindConstants, D3D11.UsageDefault);
        (_edgePixel, _lightPixel, _lightSamplePixel) = (Pixel("EdgePixel"), Pixel("LightPixel"), Pixel("LightSamplePixel"));
        _always = D3D11.CreateDepthState(_device, false, D3D11.CompareAlways, D3D11.CompareAlways);
        _notMarked = D3D11.CreateDepthState(_device, false, D3D11.CompareAlways, D3D11.CompareNotEqual);
        _lightBlend = D3D11.CreateBlend(_device, D3D11.BlendOne, D3D11.BlendSecondColor);
    }

    private void ReleaseLights()
    {
        ReleaseCubes();
        D3D11.Release(ref _lightBlend);
        D3D11.Release(ref _notMarked);
        D3D11.Release(ref _always);
        D3D11.Release(ref _lightSamplePixel);
        D3D11.Release(ref _lightPixel);
        D3D11.Release(ref _edgePixel);
        D3D11.Release(ref _lightNumbers);
    }

    #endregion
}
