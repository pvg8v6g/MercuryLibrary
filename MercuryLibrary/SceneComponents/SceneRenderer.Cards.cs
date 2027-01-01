using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MercuryLibrary.CanvasComponents;
using MercuryLibrary.Direct3D;
using MercuryLibrary.Enumerations;
using MercuryLibrary.ImageComponents;
using Microsoft.Graphics.Canvas;
using Microsoft.UI;
using Windows.Foundation;

namespace MercuryLibrary.SceneComponents;

/// <summary>What's flat in a scene: waterfalls (Shaders\SceneWaterfall.hlsl), smoke and mist, drops of water, and fog over it all (Shaders\SceneCard.hlsl).</summary>
public sealed partial class SceneRenderer
{
    #region Constants

    private const int MostCards = 256;
    private const int MostRows = 12;

    // how many pieces a waterfall is made of from one end of its edge to the other
    private const int EdgeParts = 12;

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

    // the image files on them, and when they were last shown
    private readonly Dictionary<string, (Task<CanvasBitmap?> Image, long Used)> _images = [];
    private bool _hasFog;

    private IntPtr _cardNumbers, _fallsNumbers, _fallsPlace, _cardVertex, _cardPixel, _overPixel, _contactPixel, _fallsVertex, _fallsPixel, _ready, _laidOver;

    #endregion

    #region Pictures

    // what Win2D draws, which has to be before the device is ours
    private void DrawPictures(CanvasDevice device, CanvasRenderTarget target, Scene scene, double seconds)
    {
        var (camera, size) = (scene.Camera, target.SizeInPixels);
        var eye = new Sight(camera.ViewLens((float) size.Width / size.Height));
        foreach (var file in scene.ReadyImages) ImageOf(device, file);
        List<SceneCard> shown = [.. scene.Cards.Now.Where(x => x.IsShown)];
        foreach (var falls in scene.Waterfalls.Now)
            if (falls.Update(seconds, camera) is { } mist) shown.Add(mist);
        foreach (var old in _images.Where(x => _frame - x.Value.Used > Kept && x.Value.Image.IsCompleted).Select(x => x.Key).ToArray())
        {
            _images[old].Image.Result?.Dispose();
            _images.Remove(old);
        }

        shown.RemoveAll(x => x.Picture.Opacity <= 0 || x.Area.Width < 1 || x.Area.Height < 1 || !eye.Sees(x.At, (float) (Math.Max(Math.Abs(x.Area.Left), Math.Abs(x.Area.Right)) + Math.Max(Math.Abs(x.Area.Top), Math.Abs(x.Area.Bottom))) / x.PixelsPerTile));
        foreach (var gone in _cards.Keys.Except(shown).ToArray())
        {
            _cards[gone].Dispose();
            _cards.Remove(gone);
        }

        foreach (var card in shown)
        {
            var image = ImageOf(device, card.Picture.ImagePath);
            if (image is null && card.Picture.ImagePath.Length > 0) continue;

            // an image is drawn as big as it is, and the card stretches it
            var part = image is null ? card.Area : card.Picture.Viewport ?? new Rect(0, 0, image.Size.Width, image.Size.Height);
            var (wide, tall) = ((float) Math.Ceiling(part.Width), (float) Math.Ceiling(part.Height));
            if (wide < 1 || tall < 1) continue;

            // turned or stretched about its middle it needs more room
            var (own, around) = (new Vector2(wide, tall), Vector2.Zero);
            card.Grown = Vector2.One;
            if (image is not null && (card.Picture.Rotate != 0 || card.Picture.ScaleX != 1 || card.Picture.ScaleY != 1))
            {
                var (stretched, (sin, cos)) = (own * new Vector2(MathF.Abs(card.Picture.ScaleX), MathF.Abs(card.Picture.ScaleY)), MathF.SinCos(card.Picture.Rotate * MathF.PI / 180));
                var room = Vector2.Max(own, new Vector2((stretched.X * MathF.Abs(cos)) + (stretched.Y * MathF.Abs(sin)), (stretched.X * MathF.Abs(sin)) + (stretched.Y * MathF.Abs(cos))));
                around = new Vector2(MathF.Ceiling((room.X - wide) / 2), MathF.Ceiling((room.Y - tall) / 2));
                (wide, tall) = (wide + (around.X * 2), tall + (around.Y * 2));
                card.Grown = new Vector2(wide, tall) / own;
            }

            if (!_cards.TryGetValue(card, out var picture) || !IsFor(picture, wide, tall))
            {
                picture?.Dispose();
                _cards[card] = picture = new CanvasRenderTarget(device, wide, tall, 96);
            }

            Clear(picture);
            if (image is not null)
            {
                (card.Picture.X, card.Picture.Y) = ((int) around.X, (int) around.Y);
                using var session = picture.CreateDrawingSession();
                GameCanvasView.DrawSprite(session, device, image, card.Picture, null);
                continue;
            }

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

    // nothing until it has been read
    private CanvasBitmap? ImageOf(CanvasDevice device, string file)
    {
        if (file.Length == 0) return null;

        var path = Path.IsPathRooted(file) ? file : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file);
        var image = _images.TryGetValue(path, out var kept) ? kept.Image : Task.Run(() => ReadAsync(device, path));
        _images[path] = (image, _frame);
        return image.IsCompletedSuccessfully ? image.Result : null;

        static async Task<CanvasBitmap?> ReadAsync(CanvasDevice device, string path)
        {
            try
            {
                return File.Exists(path) ? await CanvasBitmap.LoadAsync(device, path, 96) : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException)
            {
                return null;
            }
        }
    }

    private void LeavePictures()
    {
        foreach (var (image, _) in _images.Values) _ = image.ContinueWith(x => x.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
        _images.Clear();
        foreach (var picture in _cards.Values) picture.Dispose();
        _cards.Clear();
        _fog?.Dispose();
        _fog = null;
    }

    private void ShowPicture(CanvasRenderTarget picture, uint slot = 0)
    {
        var texture = Direct3DInterop.GetDxgiInterface(picture, Direct3DInterop.Texture2D);
        var view = D3D11.CreateShaderResourceView(_device, texture);

        // the graphics card keeps what it's given for as long as it needs it
        D3D11.SetPicture(_context, slot, view);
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
            Span<byte> numbers = stackalloc byte[Unsafe.SizeOf<FallsPlace>() + (Unsafe.SizeOf<Vector4>() * (MostRows + EdgeParts + 1))];
            numbers.Clear();
            MemoryMarshal.Write(numbers, new FallsPlace(view, new Vector4(falls.Left, 1 / MathF.Max(falls.Drop, 0.01f)), new Vector4(falls.Right - falls.Left, 0), new Vector4(camera.ToEye * falls.Nearer, 0), new Vector4(_width, _height, falls.Size.X, rows.Count)));
            var places = MemoryMarshal.Cast<byte, Vector4>(numbers[Unsafe.SizeOf<FallsPlace>()..]);
            for (var i = 0; i < rows.Count; i++) places[i] = new Vector4(rows[i].From, rows[i].Down);
            for (var i = 0; i <= EdgeParts; i++) places[MostRows + i] = new Vector4(falls.EdgeAt(i / (float) EdgeParts), 0);
            D3D11.Update<byte>(_context, _fallsPlace, numbers);
            D3D11.Draw(_context, (uint) ((rows.Count - 1) * 6 * EdgeParts));
        }

        EndFlat();
    }

    // on the ground before anybody stands on it
    private void DrawContacts(IEnumerable<SceneModel> models, SceneCamera camera, Matrix4x4 view)
    {
        CardShown[] all = [.. models.Where(x => x is { Contact: > 0, ContactWidth: > 0 }).Take(MostCards).Select(x => new CardShown(new Vector4(x.At, x.ContactWidth / 2), new Vector4(camera.Right * x.ContactWidth, 0), new Vector4(camera.Up * (x.ContactWidth * 2), 0), new Vector4(0, 0, 0, Math.Clamp(x.Contact * x.Opacity, 0, 1)), new Vector4(0, 0, 1, 1)))];
        if (all.Length == 0) return;

        TakePicture();
        StartFlat(_cardNumbers);
        D3D11.SetBlend(_context, _laidOver);
        D3D11.SetDepthState(_context, _always, Solid);
        D3D11.SetPicture(_context, 1, _farSeen);
        D3D11.SetShaders(_context, _cardVertex, _contactPixel);
        Matrix4x4.Invert(view, out var back);
        UpdateCards(all, new CardNumbers(view, back, new Vector4(camera.ToEye, 0), new Vector4(_width, _height, 0, 0)));
        D3D11.Draw(_context, 6, (uint) all.Length);
        EndFlat();
        D3D11.SetTarget(_context, _colorView, _depthView, _width, _height);
    }

    private void UpdateCards(ReadOnlySpan<CardShown> shown, CardNumbers first)
    {
        var numbers = new byte[Unsafe.SizeOf<CardNumbers>() + (Unsafe.SizeOf<CardShown>() * MostCards)];
        MemoryMarshal.Write(numbers, first);
        shown.CopyTo(MemoryMarshal.Cast<byte, CardShown>(numbers.AsSpan(Unsafe.SizeOf<CardNumbers>())));
        D3D11.Update<byte>(_context, _cardNumbers, numbers);
    }

    // before the lights, which are on it like on what's behind it
    private void DrawFog()
    {
        if (!_hasFog) return;

        StartFlat(_cardNumbers);
        D3D11.SetBlend(_context, _laidOver);
        D3D11.SetDepthState(_context, _always, Solid);
        D3D11.SetShaders(_context, _coverVertex, _overPixel);
        ShowPicture(_fog!);
        D3D11.Draw(_context, 3);
        EndFlat();
    }

    // after the lights: those that get dark at night have them on themselves, and the fog over them
    private void DrawCards(Scene scene, SceneCamera camera, Matrix4x4 view, double seconds, bool isLit)
    {
        SceneCard[] cards = [.. _cards.Keys.Where(x => x.IsLit == isLit).OrderBy(x => Vector3.Dot(x.At, camera.ToEye) + x.Nearer)];
        var drops = isLit ? Drops(scene, camera, seconds) : [];
        if (cards.Length == 0 && drops.Count == 0) return;

        if (cards.Length > 0) TakePicture();
        StartFlat(_cardNumbers);
        D3D11.SetBlend(_context, _laidOver);
        D3D11.SetPicture(_context, 1, _farSeen);
        D3D11.SetConstants(_context, 2, _lightNumbers);
        D3D11.SetPicture(_context, 2, _cubes.Seen);
        D3D11.SetPicture(_context, 3, _stillCubes.Seen);
        if (isLit && _hasFog) ShowPicture(_fog!, 4);
        D3D11.SetShaders(_context, _cardVertex, _cardPixel);
        Matrix4x4.Invert(view, out var back);
        if (drops.Count > 0) Draw(CollectionsMarshal.AsSpan(drops), 0.3f);
        foreach (var card in cards)
        {
            ShowPicture(_cards[card]);
            Draw(Shown(card, camera), card.Nearer);
        }

        EndFlat();
        return;

        void Draw(ReadOnlySpan<CardShown> shown, float nearer)
        {
            UpdateCards(shown, new CardNumbers(view, back, new Vector4(camera.ToEye, nearer), new Vector4(_width, _height, isLit && _isLit ? 1 : 0, isLit && _hasFog ? 1 : 0)));
            D3D11.Draw(_context, 6, (uint) shown.Length);
        }
    }

    // turned to the camera, and what's below its spot on the ground if it's to lie there
    private static CardShown[] Shown(SceneCard card, SceneCamera camera)
    {
        var (area, tile) = (card.Area, card.PixelsPerTile);
        if (card.Grown != Vector2.One) area = new Rect(area.X - (area.Width * (card.Grown.X - 1) / 2), area.Y - (area.Height * (card.Grown.Y - 1) / 2), area.Width * card.Grown.X, area.Height * card.Grown.Y);
        var along = card.Along ?? camera.Right;
        var right = along * (float) area.Width / 2 / tile;
        var middle = card.At + (along * (float) (area.X + (area.Width / 2)) / tile);
        var (top, bottom) = ((float) area.Top / tile, (float) area.Bottom / tile);
        if (!card.IsOnGround || top >= 0 || bottom <= 0 || camera.ToEye.Z < 0.1f) return [Part(top, bottom, camera.Up, card.Softness)];

        // as much longer as it looks shorter
        return [Part(top, 0, camera.Up, card.Softness), Part(0, bottom, new Vector3(camera.Up.X, camera.Up.Y, 0) / (camera.ToEye.Z * camera.ToEye.Z), 0)];

        CardShown Part(float from, float to, Vector3 up, float softness) => new(new Vector4(middle - (up * (from + to) / 2), softness), new Vector4(right, 0), new Vector4(up * (to - from) / 2, 0), new Vector4(1, 1, 1, Brightens(card.Picture) ? 0 : 1), new Vector4(0, (from - top) / (bottom - top), 1, (to - top) / (bottom - top)));
    }

    // it's added to what's behind it instead of covering it
    private static bool Brightens(PictureBox picture) => picture.BlendMode is BlendMode.LinearDodge or BlendMode.ColorDodge or BlendMode.Screen or BlendMode.Lighten;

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
        for (var i = 1u; i < 5; i++) D3D11.SetPicture(_context, i, IntPtr.Zero);
        D3D11.SetConstants(_context, 1, _frameNumbers);
    }

    #endregion

    #region Resources

    private void MakeCards()
    {
        _cardNumbers = Room<CardNumbers>(Unsafe.SizeOf<CardShown>() * MostCards);
        _fallsPlace = Room<FallsPlace>(Unsafe.SizeOf<Vector4>() * MostRows);
        _fallsNumbers = Room<FallsLook>(0);
        (_cardVertex, _cardPixel, _overPixel, _contactPixel) = (VertexOnly("CardVertex"), Pixel("CardPixel"), Pixel("OverPixel"), Pixel("ContactPixel"));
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
        D3D11.Release(ref _contactPixel);
        D3D11.Release(ref _overPixel);
        D3D11.Release(ref _cardPixel);
        D3D11.Release(ref _cardVertex);
        D3D11.Release(ref _fallsNumbers);
        D3D11.Release(ref _fallsPlace);
        D3D11.Release(ref _cardNumbers);
    }

    #endregion
}
