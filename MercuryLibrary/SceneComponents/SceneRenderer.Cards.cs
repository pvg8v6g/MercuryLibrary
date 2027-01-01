using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MercuryLibrary.CanvasComponents;
using MercuryLibrary.Direct3D;
using MercuryLibrary.ImageComponents;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;

namespace MercuryLibrary.SceneComponents;

/// <summary>What's flat in a scene: waterfalls (Shaders\SceneWaterfall.hlsl), smoke and mist, drops of water, and fog over it all (Shaders\SceneCard.hlsl).</summary>
public sealed partial class SceneRenderer
{
    #region Constants

    private const int MostCards = 256;
    private const int MostRows = 12;

    #endregion

    #region Structures

    [StructLayout(LayoutKind.Sequential)]
    private record struct CardNumbers(Matrix4x4 View, Matrix4x4 Back, Vector4 ToEye, Vector4 Screen);

    [StructLayout(LayoutKind.Sequential)]
    private record struct CardShown(Vector4 At, Vector4 Across, Vector4 Up, Vector4 Colour, Vector4 Part);

    [StructLayout(LayoutKind.Sequential)]
    private record struct FallsPlace(Matrix4x4 View, Vector4 Left, Vector4 Along, Vector4 Nearer, Vector4 Screen);

    // the numbers Waterfall.hlsl declares, in its order
    [StructLayout(LayoutKind.Explicit, Size = 96)]
    private struct FallsLook
    {
        [FieldOffset(0)] public float Time;
        [FieldOffset(12)] public float PixelScale;
        [FieldOffset(16)] public Vector2 Size;
        [FieldOffset(24)] public float Speed;
        [FieldOffset(28)] public float Lip;
        [FieldOffset(32)] public float Foot;
        [FieldOffset(36)] public float Approach;
        [FieldOffset(40)] public float LipBrightness;
        [FieldOffset(48)] public Vector3 SheetColor;
        [FieldOffset(64)] public Vector3 StreakColor;
        [FieldOffset(76)] public float Strength;
        [FieldOffset(80)] public float Seed;
    }

    #endregion

    #region Fields

    // the pictures on the cards, drawn by Win2D before the scene
    private readonly Dictionary<SceneCard, CanvasRenderTarget> _cards = [];
    private CanvasRenderTarget? _fog;
    private bool _hasFog;

    private IntPtr _cardNumbers, _fallsNumbers, _fallsPlace, _cardVertex, _cardPixel, _overPixel, _fallsVertex, _fallsPixel, _ready, _laidOver;

    #endregion

    #region Pictures

    // what Win2D draws, which has to be before the device is ours
    private void DrawPictures(CanvasDevice device, CanvasRenderTarget target, Scene scene, double seconds)
    {
        var (camera, size) = (scene.Camera, target.SizeInPixels);
        var eye = new Sight(camera.ViewLens((float) size.Width / size.Height));
        List<SceneCard> shown = [.. scene.Cards.Now.Where(x => x.IsShown)];
        foreach (var falls in scene.Waterfalls.Now)
            if (falls.Update(seconds, camera) is { } mist) shown.Add(mist);
        shown.RemoveAll(x => x.Picture.Opacity <= 0 || x.Area.Width < 1 || x.Area.Height < 1 || !eye.Sees(x.At, (float) (Math.Max(Math.Abs(x.Area.Left), Math.Abs(x.Area.Right)) + Math.Max(Math.Abs(x.Area.Top), Math.Abs(x.Area.Bottom))) / x.PixelsPerTile));
        foreach (var gone in _cards.Keys.Except(shown).ToArray())
        {
            _cards[gone].Dispose();
            _cards.Remove(gone);
        }

        foreach (var card in shown)
        {
            var (wide, tall) = ((float) Math.Ceiling(card.Area.Width), (float) Math.Ceiling(card.Area.Height));
            if (!_cards.TryGetValue(card, out var picture) || !IsFor(picture, wide, tall))
            {
                picture?.Dispose();
                _cards[card] = picture = new CanvasRenderTarget(device, wide, tall, 96);
            }

            Clear(picture);
            (card.Picture.X, card.Picture.Y) = ((int) -Math.Floor(card.Area.X), (int) -Math.Floor(card.Area.Y));
            SceneDrawing.Draw(card.Picture, picture, picture, seconds);
        }

        _hasFog = scene.Fog is { Density: > 0, Intensity: > 0 };
        if (!_hasFog) return;

        if (_fog is null || !IsFor(_fog, size.Width, size.Height))
        {
            _fog?.Dispose();
            _fog = new CanvasRenderTarget(device, size.Width, size.Height, 96);
        }

        Clear(_fog);
        var fog = scene.Fog!;
        var scroll = camera.Scroll(size.Height);
        (fog.ScrollX, fog.ScrollY) = (scroll.X, scroll.Y);
        SceneDrawing.Draw(fog, _fog, _fog, seconds);
        return;

        static bool IsFor(CanvasRenderTarget picture, float wide, float tall) => picture.Size.Width.Equals(wide) && picture.Size.Height.Equals(tall);

        static void Clear(CanvasRenderTarget picture)
        {
            using var session = picture.CreateDrawingSession();
            session.Clear(Colors.Transparent);
        }
    }

    private void LeavePictures()
    {
        foreach (var picture in _cards.Values) picture.Dispose();
        _cards.Clear();
        _fog?.Dispose();
        _fog = null;
    }

    private void ShowPicture(CanvasRenderTarget picture)
    {
        var texture = Direct3DInterop.GetDxgiInterface(picture, Direct3DInterop.Texture2D);
        var view = D3D11.CreateShaderResourceView(_device, texture);

        // the graphics card keeps what it's given for as long as it needs it
        D3D11.SetPicture(_context, 0, view);
        D3D11.Release(ref view);
        D3D11.Release(ref texture);
    }

    #endregion

    #region Drawing

    private void DrawWaterfalls(Scene scene, SceneCamera camera, Matrix4x4 view, double seconds, Sight eye)
    {
        SceneWaterfall[] all = [.. scene.Waterfalls.Now.Where(x => x.IsShown && x.Falls.Strength > 0 && x.Size.X > 0 && eye.Sees((x.Left + x.Right) / 2, Vector3.Distance(x.Left, x.Right) + x.Drop + x.Out + 1))];
        if (all.Length == 0) return;

        TakePicture();
        StartFlat(_fallsPlace);
        D3D11.SetConstants(_context, 0, _fallsNumbers);
        D3D11.SetPicture(_context, 0, _flatSeen);
        D3D11.SetShaders(_context, _fallsVertex, _fallsPixel);
        foreach (var falls in all)
        {
            var (look, rows) = (falls.Falls, falls.Rows());
            D3D11.Update(_context, _fallsNumbers,
            [
                new FallsLook
                {
                    Time = (float) (seconds % 3000.0), PixelScale = _height / camera.Tall / falls.PixelsPerTile, Size = falls.Size, Speed = look.Speed, Lip = MathF.Max(look.Lip, 0.5f), Foot = MathF.Max(look.Foot, 0.5f), Approach = MathF.Max(look.Approach, 0),
                    LipBrightness = MathF.Max(look.LipBrightness, 0), SheetColor = look.SheetColor, StreakColor = look.StreakColor, Strength = Math.Clamp(look.Strength, 0, 1), Seed = RuntimeHelpers.GetHashCode(look) % 997 * 1.37f
                }
            ]);
            Span<byte> numbers = stackalloc byte[Unsafe.SizeOf<FallsPlace>() + (Unsafe.SizeOf<Vector4>() * MostRows)];
            numbers.Clear();
            MemoryMarshal.Write(numbers, new FallsPlace(view, new Vector4(falls.Left, 0), new Vector4(falls.Right - falls.Left, 0), new Vector4(camera.ToEye * falls.Nearer, 0), new Vector4(_width, _height, falls.Size.X, rows.Count)));
            var places = MemoryMarshal.Cast<byte, Vector4>(numbers[Unsafe.SizeOf<FallsPlace>()..]);
            for (var i = 0; i < rows.Count; i++) places[i] = new Vector4(rows[i].From, rows[i].Down);
            D3D11.Update<byte>(_context, _fallsPlace, numbers);
            D3D11.Draw(_context, (uint) (rows.Count - 1) * 6);
        }

        EndFlat();
    }

    // those that get dark at night are drawn before the lights, and the others after them
    private void DrawCards(Scene scene, SceneCamera camera, Matrix4x4 view, double seconds, bool isLit)
    {
        SceneCard[] cards = [.. _cards.Keys.Where(x => x.IsLit == isLit).OrderBy(x => Vector3.Dot(x.At, camera.ToEye) + x.Nearer)];
        var drops = isLit ? Drops(scene, camera, seconds) : [];
        if (cards.Length == 0 && drops.Count == 0 && !(isLit && _hasFog)) return;

        if (cards.Length > 0) TakePicture();
        StartFlat(_cardNumbers);
        D3D11.SetBlend(_context, _laidOver);
        D3D11.SetPicture(_context, 1, _farSeen);
        D3D11.SetShaders(_context, _cardVertex, _cardPixel);
        Matrix4x4.Invert(view, out var back);
        if (drops.Count > 0) Draw(CollectionsMarshal.AsSpan(drops), 0.3f);
        foreach (var card in cards)
        {
            ShowPicture(_cards[card]);
            Draw(Shown(card, camera), card.Nearer);
        }

        if (isLit && _hasFog)
        {
            D3D11.SetDepthState(_context, _always, Solid);
            D3D11.SetShaders(_context, _coverVertex, _overPixel);
            ShowPicture(_fog!);
            D3D11.Draw(_context, 3);
        }

        EndFlat();
        return;

        void Draw(ReadOnlySpan<CardShown> shown, float nearer)
        {
            var numbers = new byte[Unsafe.SizeOf<CardNumbers>() + (Unsafe.SizeOf<CardShown>() * MostCards)];
            MemoryMarshal.Write(numbers, new CardNumbers(view, back, new Vector4(camera.ToEye, nearer), new Vector4(_width, _height, 0, 0)));
            shown.CopyTo(MemoryMarshal.Cast<byte, CardShown>(numbers.AsSpan(Unsafe.SizeOf<CardNumbers>())));
            D3D11.Update<byte>(_context, _cardNumbers, numbers);
            D3D11.Draw(_context, 6, (uint) shown.Length);
        }
    }

    // turned to the camera, and what's below its spot on the ground if it's to lie there
    private static CardShown[] Shown(SceneCard card, SceneCamera camera)
    {
        var (area, tile) = (card.Area, card.PixelsPerTile);
        var along = card.Along ?? camera.Right;
        var right = along * (float) area.Width / 2 / tile;
        var middle = card.At + (along * (float) (area.X + (area.Width / 2)) / tile);
        var (top, bottom) = ((float) area.Top / tile, (float) area.Bottom / tile);
        if (!card.IsOnGround || top >= 0 || bottom <= 0 || camera.ToEye.Z < 0.1f) return [Part(top, bottom, camera.Up, card.Softness)];

        // as much longer as it looks shorter
        return [Part(top, 0, camera.Up, card.Softness), Part(0, bottom, new Vector3(camera.Up.X, camera.Up.Y, 0) / (camera.ToEye.Z * camera.ToEye.Z), 0)];

        CardShown Part(float from, float to, Vector3 up, float softness) => new(new Vector4(middle - (up * (from + to) / 2), softness), new Vector4(right, 0), new Vector4(up * (to - from) / 2, 0), Vector4.One, new Vector4(0, (from - top) / (bottom - top), 1, (to - top) / (bottom - top)));
    }

    // what the waters' splashes throw up, as it stands over where it came from
    private static List<CardShown> Drops(Scene scene, SceneCamera camera, double seconds)
    {
        var all = new List<CardShown>();
        foreach (var water in scene.Waters.Now.Where(x => x is { IsShown: true, HasSpray: true }))
        foreach (var (position, radius, alpha, from) in water.Water.Drops(seconds))
        {
            if (all.Count == MostCards) return all;
            if (water.Water.SurfaceAt(from.X, from.Y) is not { } level) continue;

            // its place on the canvas has nothing to do with where it is here
            var flat = water.Water;
            var away = new Vector2((position.X - flat.X) / flat.ScaleX, (position.Y - flat.Y) / flat.ScaleY) - from;
            var at = water.At + new Vector3(from.X / water.PixelsPerTile, -from.Y / water.Flat / water.PixelsPerTile, level * water.TilesPerLevel);
            at += ((camera.Right * away.X) - (camera.Up * away.Y)) / water.PixelsPerTile;
            var size = radius / flat.ScaleX / water.PixelsPerTile;
            var thick = 210 / 255f * alpha;
            all.Add(new CardShown(new Vector4(at, 0), new Vector4(camera.Right * size, 1), new Vector4(camera.Up * size, 0), new Vector4(new Vector3(228, 240, 244) / 255 * thick, thick), new Vector4(0, 0, 1, 1)));
        }

        return all;
    }

    // their colours are worked out as they look on the screen, as on a flat canvas
    private void StartFlat(IntPtr numbers)
    {
        D3D11.SetTarget(_context, _plainView, _depthView, _width, _height);
        D3D11.SetLayout(_context, IntPtr.Zero);
        D3D11.SetRasterizer(_context, _both);
        D3D11.SetDepthState(_context, _ready, Solid);
        D3D11.SetSampler(_context, 0, _smooth);
        D3D11.SetConstants(_context, 1, numbers);
    }

    private void EndFlat()
    {
        D3D11.SetBlend(_context, IntPtr.Zero);
        D3D11.SetPicture(_context, 0, IntPtr.Zero);
        D3D11.SetPicture(_context, 1, IntPtr.Zero);
        D3D11.SetConstants(_context, 1, _frameNumbers);
    }

    #endregion

    #region Resources

    private void MakeCards()
    {
        _cardNumbers = Room<CardNumbers>(Unsafe.SizeOf<CardShown>() * MostCards);
        _fallsPlace = Room<FallsPlace>(Unsafe.SizeOf<Vector4>() * MostRows);
        _fallsNumbers = Room<FallsLook>(0);
        (_cardVertex, _cardPixel, _overPixel) = (VertexOnly("CardVertex"), Pixel("CardPixel"), Pixel("OverPixel"));
        (_fallsVertex, _fallsPixel) = (VertexOnly("WaterfallVertex"), Pixel("WaterfallPixel"));
        _ready = D3D11.CreateDepthState(_device, false, D3D11.CompareLessEqual, D3D11.CompareAlways);
        _laidOver = D3D11.CreateBlend(_device, D3D11.BlendOne, D3D11.BlendInverseSourceAlpha);

        IntPtr Room<T>(int more) => D3D11.CreateBuffer<byte>(_device, new byte[Unsafe.SizeOf<T>() + more], D3D11.BindConstants, D3D11.UsageDefault);
    }

    private void ReleaseCards()
    {
        D3D11.Release(ref _laidOver);
        D3D11.Release(ref _ready);
        D3D11.Release(ref _fallsPixel);
        D3D11.Release(ref _fallsVertex);
        D3D11.Release(ref _overPixel);
        D3D11.Release(ref _cardPixel);
        D3D11.Release(ref _cardVertex);
        D3D11.Release(ref _fallsNumbers);
        D3D11.Release(ref _fallsPlace);
        D3D11.Release(ref _cardNumbers);
    }

    #endregion
}
