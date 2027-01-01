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

    // the ones that light the most of the view cast everybody's shadows, each all around itself on the six sides of a cube.
    // The next ones know only what stands still, walls above all, so they're hardly ever drawn again and stop there too
    private const int MostCasting = 8;
    private const int MostStill = 24;

    // the mark of pixels that hold more than one thing
    private const uint Edge = 8;

    #endregion

    #region Structures

    [StructLayout(LayoutKind.Sequential)]
    private record struct LightNumbers(Matrix4x4 Back, Vector4 ToEye, Vector4 Ambient, Vector4 Screen);

    [StructLayout(LayoutKind.Sequential)]
    private record struct LightShown(Vector4 At, Vector4 Colour, Vector4 Cone, Vector4 More);

    // one side of what a light sees around it that has to be drawn in this frame, and who's in it
    private sealed record LightSide(SceneLight Light, IntPtr Target, uint Size, Matrix4x4 View, Sight Sight, SceneLand[] Lands, SceneModel[] Bodies, SceneModel[] Props);

    // room for what lights see around them
    private sealed class LightCubes(uint size)
    {
        private IntPtr _all, _seen;

        public IntPtr Seen => _seen;

        public IntPtr[] Sides { get; private set; } = [];

        public uint Size => size;

        // whether there's new room, with nothing in it yet
        public bool MakeRoom(IntPtr device, int count)
        {
            if (count * 6 <= Sides.Length) return false;

            Release();
            var room = BitOperations.RoundUpToPowerOf2((uint) count);
            _all = D3D11.CreateTexture(device, new D3D11.TextureDesc
            {
                Width = size, Height = size, MipLevels = 1, ArraySize = room * 6, SampleCount = 1, Format = D3D11.FormatAny16, BindFlags = D3D11.BindDepth | D3D11.BindShaderResource, Misc = D3D11.MiscCube
            });
            _seen = D3D11.CreateCubesView(device, _all, D3D11.FormatDepth16Seen, room);
            Sides = [.. Enumerable.Range(0, (int) room * 6).Select(x => D3D11.CreateDepthView(device, _all, D3D11.FormatDepth16, (uint) x))];
            return true;
        }

        public void Release()
        {
            foreach (var side in Sides)
            {
                var one = side;
                D3D11.Release(ref one);
            }

            Sides = [];
            D3D11.Release(ref _seen);
            D3D11.Release(ref _all);
        }
    }

    #endregion

    #region Fields

    private readonly Dictionary<SceneLight, (int Slot, int Around, bool IsStill, bool[] HadBody)> _casting = [];
    private readonly LightCubes _cubes = new(512), _stillCubes = new(256);
    private bool _isLit;
    private IntPtr _lightNumbers, _edgePixel, _lightPixel, _lightSamplePixel, _depthRead, _always, _notMarked, _lightBlend;

    #endregion

    #region Shadows

    // the lights to be seen, those that light the most of the picture first
    private List<SceneLight> LightsIn(Scene scene, double seconds, Sight eye, float aspect)
    {
        var (camera, tall) = (scene.Camera, scene.Camera.Tall / 2);
        return [.. scene.Lights.Now.Where(x => x.IsShown && x.Light.BrightnessAt(seconds) * x.Light.Opacity > 0 && eye.Sees(x.At, x.Reach)).OrderByDescending(Share).Take(MostLights)];

        float Share(SceneLight light)
        {
            var away = light.At - camera.Middle;
            var seen = Seen(Vector3.Dot(away, camera.Right), tall * aspect) * Seen(Vector3.Dot(away, camera.Up), tall) * light.Light.Intensity * light.Light.Opacity;

            // one that has its shadows already keeps them rather than taking turns with another
            return _casting.TryGetValue(light, out var cast) && !cast.IsStill ? seen * 1.25f : seen;

            float Seen(float at, float side) => MathF.Max(MathF.Min(at + light.Reach, side) - MathF.Max(at - light.Reach, -side), 0.01f);
        }
    }

    private List<LightSide> CastingOf(List<SceneLight> lights, SceneLand[] lands, List<SceneModel> bodies, List<SceneModel> props)
    {
        SceneLight[] chosen = [.. lights.Where(x => x.Light.CastsShadows).Take(MostCasting + MostStill)];
        foreach (var (light, cast) in _casting.ToArray())
            if (Array.IndexOf(chosen, light) is var place && (place < 0 || cast.IsStill != place >= MostCasting)) _casting.Remove(light);
        if (chosen.Length == 0) return [];

        if (_cubes.MakeRoom(_device, Math.Min(chosen.Length, MostCasting))) Forget(false);
        if (chosen.Length > MostCasting && _stillCubes.MakeRoom(_device, chosen.Length - MostCasting)) Forget(true);

        // most of a big world is nowhere near any of them
        var middle = chosen[0].At;
        var far = chosen.Max(x => Vector3.Distance(x.At, middle) + x.Reach);
        bodies = [.. bodies.Where(IsAround)];
        props = [.. props.Where(IsAround)];
        var all = new List<LightSide>();
        foreach (var (light, number) in chosen.Select((x, i) => (x, i)))
        {
            var (at, reach, isStill) = (light.At, light.Reach, number >= MostCasting);
            SceneLand[] near = [.. lands.Where(x => IsNear(x.Box) && ShapeOf(x, lands) is not null)];
            SceneModel[] moving = isStill ? [] : [.. bodies.Where(Casts)], standing = [.. props.Where(Casts)];

            // what's round it from where it is, in any order: a world that's moved as a whole, as a game does when its next map
            // becomes the middle, looks the same to it
            var around = reach.GetHashCode();
            foreach (var land in near) around += HashCode.Combine(From(land.At), land.HasStones, RuntimeHelpers.GetHashCode(ShapeOf(land, lands)));
            foreach (var model in standing) around += HashCode.Combine(From(model.At), model.Turn, model.Size, model.Shape, RuntimeHelpers.GetHashCode(model.Model), RuntimeHelpers.GetHashCode(model.HiddenParts));
            var isNew = !_casting.TryGetValue(light, out var before) || before.Around != around;
            var slot = _casting.ContainsKey(light) ? before.Slot : Enumerable.Range(0, isStill ? MostStill : MostCasting).First(x => _casting.Values.All(c => c.Slot != x || c.IsStill != isStill));
            var hadBody = isNew ? new bool[6] : before.HadBody;
            _casting[light] = (slot, around, isStill, hadBody);
            var closest = MathF.Min(0.3f, reach / 4);
            var cubes = isStill ? _stillCubes : _cubes;
            for (var side = 0; side < 6; side++)
            {
                var view = Side(at, side, closest, reach);
                var sight = new Sight(view);

                // a side nobody is in, and nobody was, still shows what it did
                SceneModel[] inside = [.. moving.Where(x => Sees(sight, x))];
                var isSame = !isNew && inside.Length == 0 && !hadBody[side];
                hadBody[side] = inside.Length > 0;
                if (!isSame) all.Add(new LightSide(light, cubes.Sides[(slot * 6) + side], cubes.Size, view, sight, [.. near.Where(x => sight.Sees(x, 0))], inside, [.. standing.Where(x => Sees(sight, x))]));
            }

            continue;

            (int, int, int) From(Vector3 spot) => ((int) MathF.Round((spot.X - at.X) * 500), (int) MathF.Round((spot.Y - at.Y) * 500), (int) MathF.Round((spot.Z - at.Z) * 500));

            bool IsNear((Vector3 Low, Vector3 High) box) => Vector3.DistanceSquared(Vector3.Clamp(at, box.Low, box.High), at) < reach * reach;

            bool Casts(SceneModel x) => x is { HasShadow: true, Opacity: >= 1 } && !ReferenceEquals(x, light.Carrier) &&
                                        Vector3.Distance(Vector3.Transform(x.Model.Middle, x.InWorld), at) < reach + x.Reach;
        }

        return all;

        bool IsAround(SceneModel x) => Vector3.Distance(x.At, middle) < far + (x.ReachAtRest * 2) + (x.Model.Middle.Length() * x.Size * x.Widest);

        void Forget(bool isStill)
        {
            foreach (var light in _casting.Where(x => x.Value.IsStill == isStill).Select(x => x.Key).ToArray()) _casting.Remove(light);
        }
    }

    // one that isn't made yet throws its shadow once it is, unless the picture waits for it anyway
    private LandShape? ShapeOf(SceneLand land, SceneLand[] lands)
    {
        var parts = PartsOf(land);
        return parts.Shape(land, lands, !parts.HasShape && IsNeeded(land));
    }

    private void DrawLightShadows(List<LightSide> sides, List<Group> groups, SceneLand[] lands, Frame frame)
    {
        if (sides.Count == 0) return;

        D3D11.SetPicture(_context, 2, IntPtr.Zero);
        D3D11.SetPicture(_context, 3, IntPtr.Zero);
        for (var i = 0; i < sides.Count; i++)
        {
            var side = sides[i];
            D3D11.Update<Frame>(_context, _frameNumbers, [frame with { Sun = side.View }]);
            D3D11.SetTarget(_context, IntPtr.Zero, side.Target, side.Size, side.Size);
            D3D11.ClearDepth(_context, side.Target);
            D3D11.SetDepthState(_context, _deep, Solid);
            DrawLands(side.Lands, lands, true, side.Sight, null);
            D3D11.SetRasterizer(_context, _both);
            foreach (var body in side.Bodies) DrawBody(body, _bodySun, IntPtr.Zero, true);
            foreach (var group in groups) DrawProps(group, _propSun, IntPtr.Zero, true, group.ForLights[i].First, group.ForLights[i].Count);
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

    #endregion

    #region Light

    // as on a flat canvas: everything times the darkness with all the lights in it, and a share of each light on top
    private void DrawLights(Scene scene, List<SceneLight> lights, SceneCamera camera, Matrix4x4 view, double seconds)
    {
        var darkness = scene.Darkness;
        _isLit = darkness is not null || lights.Count > 0;
        if (!_isLit) return;

        Matrix4x4.Invert(view, out var back);
        var ambient = darkness is null ? Vector3.One : new Vector3(darkness.Ambient.R, darkness.Ambient.G, darkness.Ambient.B) / 255;
        Span<byte> numbers = stackalloc byte[Unsafe.SizeOf<LightNumbers>() + (Unsafe.SizeOf<LightShown>() * MostLights)];
        numbers.Clear();
        MemoryMarshal.Write(numbers, new LightNumbers(back, new Vector4(camera.ToEye, 0), new Vector4(ambient, lights.Count), new Vector4(_width, _height, darkness?.Glow ?? 1, 0)));
        var all = MemoryMarshal.Cast<byte, LightShown>(numbers[Unsafe.SizeOf<LightNumbers>()..]);
        for (var i = 0; i < lights.Count; i++)
        {
            var (light, at, reach) = (lights[i].Light, lights[i].At, lights[i].Reach);
            var bright = light.BrightnessAt(seconds) * light.Opacity / 255;
            var way = light.ConeDirection * MathF.PI / 180;
            var width = light.ConeWidth >= 360 ? -2 : MathF.Cos(Math.Clamp(light.ConeWidth, 1, 359) * MathF.PI / 360);
            all[i] = new LightShown(new Vector4(at, reach), new Vector4(light.Color.R * bright, light.Color.G * bright, light.Color.B * bright, Math.Clamp(light.Softness, 0, 1)),
                new Vector4(MathF.Cos(way), -MathF.Sin(way), width, Math.Clamp(light.Facing, 0, 1)),
                new Vector4(MathF.Max(light.FacingWrap, 0), _casting.TryGetValue(lights[i], out var cast) ? cast.Slot + (cast.IsStill ? MostCasting : 0) : -1, MathF.Min(0.3f, reach / 4), reach));
        }

        D3D11.Update<byte>(_context, _lightNumbers, numbers);
        D3D11.SetTarget(_context, _plainView, _depthRead, _width, _height);
        D3D11.SetLayout(_context, IntPtr.Zero);
        D3D11.SetRasterizer(_context, _both);
        D3D11.SetConstants(_context, 2, _lightNumbers);
        D3D11.SetPicture(_context, 0, _depthSeen);
        D3D11.SetPicture(_context, 2, _cubes.Seen);
        D3D11.SetPicture(_context, 3, _stillCubes.Seen);

        // where a pixel holds more than one thing each of its samples gets its own light. Finding them mustn't touch the
        // picture: a shader that gives no colour may still leave black
        D3D11.SetBlend(_context, _noColor);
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
        D3D11.SetPicture(_context, 2, IntPtr.Zero);
        D3D11.SetPicture(_context, 3, IntPtr.Zero);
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
        _cubes.Release();
        _stillCubes.Release();
        _casting.Clear();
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
