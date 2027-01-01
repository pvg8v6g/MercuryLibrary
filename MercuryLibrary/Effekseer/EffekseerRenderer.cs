using System.Numerics;
using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;
using MercuryLibrary.ImageComponents;
using MercuryLibrary.SceneComponents;
using Microsoft.Graphics.Canvas;

namespace MercuryLibrary.Effekseer;

/// <summary>
/// Plays the EffekseerEffect sprites of one canvas. Effekseer draws with Direct3D 11 on Win2D's own device, straight
/// onto the canvas' scene, so effects blend with what's under them and distortion effects can bend it.
/// Everything here runs on the canvas' draw thread.
/// </summary>
internal sealed class EffekseerRenderer : IDisposable
{
    #region Constants

    private const int MaxInstances = 10000;
    private const int MaxSquares = 10000;

    // Effekseer effects are made to run at 60 frames a second
    private const double FramesPerSecond = 60.0;

    #endregion

    #region Fields

    private CanvasDevice? _device;
    private IntPtr _context;
    private bool _unavailable;
    private double _lastSeconds = -1;
    private readonly Dictionary<string, int> _effects = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<EffekseerEffect, State> _states = new();
    private readonly HashSet<EffekseerEffect> _drawn = [];

    #endregion

    // what's playing for one sprite
    private sealed class State
    {
        public string Path = string.Empty;
        public int EffectId;
        public int Handle = -1;
        public int SeenPlay;
        public int SeenStop;
    }

    #region Frame

    /// <summary>
    /// Called once at the start of every frame: moves every playing effect on by the time since the last frame.
    /// </summary>
    public void BeginFrame(CanvasDevice device, double seconds)
    {
        _drawn.Clear();

        var frames = _lastSeconds < 0 ? 0.0 : (seconds - _lastSeconds) * FramesPerSecond;
        _lastSeconds = seconds;
        if (_context == IntPtr.Zero || frames <= 0) return;

        // a long stall (a breakpoint, a dragged window) shouldn't jump effects to their end
        frames = Math.Min(frames, 4.0);

        using (device.Lock())
        {
            EffekseerNative.Update(_context, (float) frames);
        }

        foreach (var (sprite, state) in _states)
        {
            if (state.Handle >= 0 && !sprite.Paused) sprite._frame += frames * sprite.Speed;
        }
    }

    /// <summary>
    /// Draws one effect onto the scene, starting, stopping and loading it as its sprite asks.
    /// </summary>
    public void Draw(CanvasDevice device, CanvasRenderTarget scene, EffekseerEffect sprite)
    {
        // one drawing another's effect keeps nothing of its own, so it isn't counted as drawn: the Source is
        if (sprite.Source is null) _drawn.Add(sprite);
        if (!EnsureContext(device))
        {
            sprite._error = "Effekseer could not start on this graphics device.";
            return;
        }

        using (device.Lock())
        {
            // the Source's effect as it was last brought in line, until the Source draws this frame
            var state = sprite.Source is { } source ? _states.GetValueOrDefault(source) : Sync(sprite);
            if (state is null || state.Handle < 0) return;

            var partCount = (sprite.Source ?? sprite)._partCount;

            var texture = Direct3DInterop.GetDxgiInterface(scene, Direct3DInterop.Texture2D);
            if (texture == IntPtr.Zero) return;

            try
            {
                if (EffekseerNative.Begin(_context, texture) == 0) return;

                // the sprite's position is in DIPs, the scene's texture in pixels
                var dpiScale = scene.Dpi / 96.0f;
                var referenceHeight = sprite.ReferenceHeight > 0 ? sprite.ReferenceHeight * dpiScale : 0.0f;
                var hidden = Hidden(sprite, partCount);
                EffekseerNative.Draw(_context, state.Handle, sprite.X * dpiScale, sprite.Y * dpiScale,
                    sprite.Mirror ? 1 : 0, referenceHeight, (int) sprite.ScreenParts, sprite.Scale, hidden, hidden.Length);
                EffekseerNative.End(_context);
            }
            finally
            {
                Marshal.Release(texture);
            }
        }
    }

    /// <summary>
    /// Draws effects standing in a 3D scene, hidden by what's nearer in its depth, starting, stopping and loading them as
    /// they ask. Target and depth are views of the same size, and the picture is the scene so far for those that bend it.
    /// The seen depth is a copy of the depth they can read, to fade out into what they cut.
    /// </summary>
    public void DrawScene(CanvasDevice device, SceneEffect[] effects, SceneCamera camera, float aspect, IntPtr target, IntPtr depth, IntPtr picture, IntPtr seenDepth, int width, int height)
    {
        foreach (var effect in effects) _drawn.Add(effect.Effect);
        if (!EnsureContext(device))
        {
            foreach (var effect in effects) effect.Effect._error = "Effekseer could not start on this graphics device.";
            return;
        }

        using (device.Lock())
        {
            if (EffekseerNative.BeginScene(_context, target, depth, picture, seenDepth, width, height) == 0) return;

            foreach (var effect in effects)
            {
                var sprite = effect.Effect;
                var state = Sync(sprite);
                var size = effect.Size * sprite.Scale;
                if (state.Handle < 0 || size <= 0) continue;

                // it plays at its own size in the middle of its own world, and the camera is brought to it instead. That way
                // everything in it grows alike, also what Effekseer leaves out of an effect's scale
                EffekseerNative.SetPlace(_context, state.Handle, [1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0]);
                var view = effect.InWorld(camera) * camera.View;
                view.Translation /= size;
                var lens = camera.Lens(aspect);

                // nearer only in depth, so it stays where it is on the picture
                lens.M43 += effect.Nearer * lens.M33;
                lens = Matrix4x4.CreateScale(size) * lens;
                if (sprite.Mirror)
                {
                    var mirror = Matrix4x4.CreateScale(-1, 1, 1);
                    (view, lens) = (mirror * view * mirror, mirror * lens);
                }

                var hidden = Hidden(sprite, sprite._partCount);
                EffekseerNative.DrawScene(_context, state.Handle, MemoryMarshal.Cast<Matrix4x4, float>([view]), MemoryMarshal.Cast<Matrix4x4, float>([lens]),
                    effect.IsOnTop ? 1 : 0, sprite.ScreenParts == EffekseerScreenParts.Hidden ? 0 : 1, effect.Softness / size, effect.Stance == SceneEffectStance.FacesCamera ? 1 : 0, hidden, hidden.Length);
            }

            EffekseerNative.End(_context);
        }
    }

    /// <summary>
    /// Called once at the end of every frame: effects whose sprites left the canvas are stopped.
    /// </summary>
    public void EndFrame(CanvasDevice device)
    {
        if (_context == IntPtr.Zero || _states.Count == _drawn.Count) return;

        using (device.Lock())
        {
            foreach (var sprite in _states.Keys.Where(s => !_drawn.Contains(s)).ToList())
            {
                var state = _states[sprite];
                if (state.Handle >= 0) EffekseerNative.Stop(_context, state.Handle);
                sprite._isPlaying = false;
                _states.Remove(sprite);
            }
        }
    }

    #endregion

    #region Playing

    // the parts the sprite leaves out: its hidden ones, and every part not in ShownParts when it has them
    private static int[] Hidden(EffekseerEffect sprite, int partCount)
    {
        if (sprite.ShownParts is not { } shown) return sprite.HiddenParts.ToArray();

        var only = shown.ToHashSet();
        return Enumerable.Range(0, partCount).Where(x => !only.Contains(x)).Union(sprite.HiddenParts).ToArray();
    }

    // brings what's playing in line with the sprite: its file, Play and Stop, looping, and its size, turn and speed
    private State Sync(EffekseerEffect sprite)
    {
        if (!_states.TryGetValue(sprite, out var state))
        {
            state = new State();
            _states[sprite] = state;
        }

        // a new file: whatever was playing stops, and the new one waits for Play (which may already be asked for)
        if (!string.Equals(state.Path, sprite.EffectPath, StringComparison.OrdinalIgnoreCase))
        {
            StopHandle(state, sprite);
            state.Path = sprite.EffectPath;
            state.EffectId = LoadEffect(sprite);
            sprite._frame = 0;
        }

        if (state.SeenStop != sprite.StopRequest)
        {
            state.SeenStop = sprite.StopRequest;
            StopHandle(state, sprite);
        }

        var replay = state.SeenPlay != sprite.PlayRequest;
        state.SeenPlay = sprite.PlayRequest;

        // finished on its own
        if (state.Handle >= 0 && EffekseerNative.Exists(_context, state.Handle) == 0)
        {
            state.Handle = -1;
            sprite._isPlaying = false;
            if (sprite.Loop) replay = true;
        }

        if (replay && state.EffectId != 0)
        {
            StopHandle(state, sprite);
            state.Handle = EffekseerNative.Play(_context, state.EffectId);
            sprite._frame = 0;
            sprite._isPlaying = state.Handle >= 0;
        }

        if (state.Handle >= 0)
        {
            EffekseerNative.SetTransform(_context, state.Handle, sprite.RotateX, sprite.RotateY, sprite.RotateZ, sprite.Scale);
            EffekseerNative.SetSpeed(_context, state.Handle, sprite.Speed);
            EffekseerNative.SetPaused(_context, state.Handle, sprite.Paused ? 1 : 0);
        }

        return state;
    }

    private void StopHandle(State state, EffekseerEffect sprite)
    {
        if (state.Handle >= 0) EffekseerNative.Stop(_context, state.Handle);
        state.Handle = -1;
        sprite._isPlaying = false;
    }

    // loads a file once per device; sprites playing the same file share it
    private int LoadEffect(EffekseerEffect sprite)
    {
        sprite._error = null;
        sprite._length = 0;
        sprite._screenPartCount = 0;
        sprite._partCount = 0;
        if (string.IsNullOrWhiteSpace(sprite.EffectPath)) return 0;

        var fullPath = Path.IsPathRooted(sprite.EffectPath)
            ? sprite.EffectPath
            : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, sprite.EffectPath);

        if (!_effects.TryGetValue(fullPath, out var id))
        {
            if (!File.Exists(fullPath))
            {
                sprite._error = $"Not found: {fullPath}";
                return 0;
            }

            id = EffekseerNative.Load(_context, fullPath);
            if (id == 0)
            {
                sprite._error = $"Effekseer could not read {Path.GetFileName(fullPath)}.";
                return 0;
            }

            _effects[fullPath] = id;
        }

        sprite._length = EffekseerNative.Length(_context, id);
        sprite._screenPartCount = EffekseerNative.ScreenPartCount(_context, id);
        sprite._partCount = EffekseerNative.PartCount(_context, id);
        return id;
    }

    #endregion

    #region Device

    // makes the Effekseer context for this device, again if the device was lost and remade
    private bool EnsureContext(CanvasDevice device)
    {
        if (_context != IntPtr.Zero && ReferenceEquals(device, _device)) return true;

        ReleaseContext();
        if (_unavailable && ReferenceEquals(device, _device)) return false;
        _device = device;

        var d3dDevice = Direct3DInterop.GetDxgiInterface(device, Direct3DInterop.Device);
        if (d3dDevice == IntPtr.Zero)
        {
            _unavailable = true;
            return false;
        }

        try
        {
            using (device.Lock())
            {
                _context = EffekseerNative.Create(d3dDevice, MaxInstances, MaxSquares);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _context = IntPtr.Zero;
        }
        finally
        {
            Marshal.Release(d3dDevice);
        }

        _unavailable = _context == IntPtr.Zero;
        return !_unavailable;
    }

    private void ReleaseContext()
    {
        foreach (var sprite in _states.Keys) sprite._isPlaying = false;
        _states.Clear();
        _effects.Clear();
        if (_context == IntPtr.Zero) return;

        EffekseerNative.Destroy(_context);
        _context = IntPtr.Zero;
    }

    #endregion

    public void Dispose()
    {
        if (_device is null)
        {
            ReleaseContext();
            return;
        }

        using (_device.Lock())
        {
            ReleaseContext();
        }
    }
}
