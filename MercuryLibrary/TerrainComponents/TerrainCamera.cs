using System.Numerics;

namespace MercuryLibrary.TerrainComponents;

/// <summary>
/// Where a <see cref="TerrainView"/> is looking from. Orbiting, it looks at a spot on the ground from a distance;
/// walking, it stands on the ground at eye height; in the game's view it looks straight on without perspective. Places are in map pixels, as in <see cref="TerrainHeights"/>, and
/// angles in degrees.
/// </summary>
public sealed class TerrainCamera
{
    #region Constants

    private const float OrbitFieldOfView = 45;
    private const float WalkFieldOfView = 65;

    private const float LowestOrbit = 5;
    private const float HighestOrbit = 89;
    private const float SteepestLook = 85;

    private const float NearestZoom = 60;
    private const float ZoomStep = 0.85f;

    private const float SmallestScale = 0.02f;
    private const float BiggestScale = 8;

    // how quickly the camera's height catches up with the ground under it, so a cliff is a quick lift and not a jump
    private const float HeightCatchUp = 9;

    // nearer than this (map pixels) the height has caught up
    private const float HeightClose = 0.05f;

    #endregion

    #region Fields

    private TerrainHeights? _heights;
    private float _yaw;
    private float _orbitPitch = 40;
    private float _walkPitch = 5;
    private float _farthestZoom = 10000;

    #endregion

    #region Properties

    public TerrainViewMode Mode { get; private set; }

    // the spot on the ground looked at when orbiting, or stood on when walking
    public Vector3 Spot { get; private set; }

    // which way it faces: 0 north, 90 east
    public float Yaw
    {
        get => Mode is TerrainViewMode.Game ? 0 : _yaw;
        set
        {
            if (Mode is not TerrainViewMode.Game) _yaw = ((value % 360) + 360) % 360;
        }
    }

    // how far down it looks: 0 is level, 90 straight down. Walking it can look up too, below 0
    public float Pitch
    {
        get => Mode switch
        {
            TerrainViewMode.Walk => _walkPitch,
            TerrainViewMode.Game => _heights?.CameraAngle ?? _orbitPitch,
            _ => _orbitPitch
        };
        set
        {
            if (Mode is TerrainViewMode.Game) return;
            if (Mode is TerrainViewMode.Walk) _walkPitch = Math.Clamp(value, -SteepestLook, SteepestLook);
            else _orbitPitch = Math.Clamp(value, LowestOrbit, HighestOrbit);
        }
    }

    // how far it is from the spot when orbiting
    public float Distance
    {
        get;
        set => field = Math.Clamp(value, NearestZoom, _farthestZoom);
    } = 1000;

    // how big the game's view draws a map pixel
    public float Scale
    {
        get;
        set => field = Math.Clamp(value, SmallestScale, BiggestScale);
    } = 1;

    // how far the eyes are above the ground when walking
    public float EyeHeight { get; set; } = 80;

    // where it looks from
    public Vector3 Position
    {
        get
        {
            if (Mode is TerrainViewMode.Walk) return Spot + new Vector3(0, EyeHeight, 0);
            if (Mode is TerrainViewMode.Game) return GameSpot - (Forward * LandSize);

            // behind a hill the camera rides over the ground instead of going into it
            var position = Spot - (Forward * Distance);
            var ground = _heights?.GroundAt(position.X, position.Z) ?? float.NaN;
            return float.IsNaN(ground) ? position : position with { Y = Math.Max(position.Y, ground + (NearestZoom / 2)) };
        }
    }

    private float FieldOfView => float.DegreesToRadians(Mode is TerrainViewMode.Walk ? WalkFieldOfView : OrbitFieldOfView);

    private Vector3 Forward
    {
        get
        {
            var (sinPitch, cosPitch) = MathF.SinCos(float.DegreesToRadians(Pitch));
            var level = LevelForward;
            return new Vector3(level.X * cosPitch, -sinPitch, level.Y * cosPitch);
        }
    }

    // the ground's height doesn't move the game's view, or it would bob up and down passing over hills
    private Vector3 GameSpot => Spot with { Y = 0 };

    private float LandSize => _heights is null ? 1 : new Vector3(_heights.Width, Math.Max(Math.Abs(_heights.Max), Math.Abs(_heights.Min)) * 2 * _heights.UnitHeight, _heights.Depth).Length() + 100;

    // the way it faces over the ground (x east, y south)
    private Vector2 LevelForward
    {
        get
        {
            var (sin, cos) = MathF.SinCos(float.DegreesToRadians(Yaw));
            return new Vector2(sin, -cos);
        }
    }

    #endregion

    #region Methods

    // looks at the whole of the land from the south, or at a spot of it
    internal void Reset(TerrainStart? start = null)
    {
        if (_heights is null) return;

        var size = new Vector2(_heights.Width, _heights.Depth).Length();
        _farthestZoom = Math.Max(NearestZoom, size * 3);
        Yaw = 0;
        _orbitPitch = 40;
        _walkPitch = 5;
        Distance = size * 1.1f;
        Scale = 1;
        Spot = new Vector3(_heights.Width / 2, 0, _heights.Depth / 2);
        if (start is not null)
        {
            Distance = Math.Min(Distance, start.Size / (2 * MathF.Tan(float.DegreesToRadians(OrbitFieldOfView) / 2)));
            Spot = new Vector3(Math.Clamp(start.X, 0, _heights.Width), 0, Math.Clamp(start.Y * _heights.Stretch, 0, _heights.Depth));
        }

        SettleHeight();
    }

    // land of the same size keeps the view, so editing the heights never moves the camera
    internal void SetHeights(TerrainHeights? heights, TerrainStart? start = null)
    {
        var sameSize = heights is not null && _heights is not null && heights.Width.Equals(_heights.Width) && heights.Depth.Equals(_heights.Depth);
        _heights = heights;
        if (!sameSize) Reset(start);
    }

    // stands where it was looking, or steps back to look at where it was standing
    internal void SetMode(TerrainViewMode mode)
    {
        if (Mode == mode) return;

        Mode = mode;
        SettleHeight();
    }

    internal void Zoom(float notches)
    {
        if (Mode is TerrainViewMode.Game)
        {
            Scale /= MathF.Pow(ZoomStep, notches);

            // zoomed out and in again it's the map's own size exactly, which is the only one that's pixel for pixel
            if (Math.Abs(Scale - 1) < 0.01f) Scale = 1;
        }
        else Distance *= MathF.Pow(ZoomStep, notches);
    }

    // slides the land with the pointer, by pixels of a view this tall
    internal void Pan(float right, float down, float viewHeight)
    {
        if (Mode is TerrainViewMode.Game)
        {
            MoveSpot(-right / Scale, down / Scale * (_heights?.Stretch ?? 1));
            return;
        }

        var perPixel = 2 * Distance * MathF.Tan(FieldOfView / 2) / Math.Max(1, viewHeight);

        // ground seen at a low angle is squashed, so the same drag goes further over it
        var squash = Math.Max(0.35f, MathF.Sin(float.DegreesToRadians(Pitch)));
        MoveSpot(-right * perPixel, down * perPixel / squash);
    }

    // walking: steps this far to the right and ahead
    internal void Step(float right, float ahead) => MoveSpot(right, ahead);

    // lets the height catch up with the ground. True while it still has some way to go
    internal bool CatchUp(float seconds)
    {
        var ground = GroundUnderSpot();
        if (float.IsNaN(ground) || Math.Abs(ground - Spot.Y) < HeightClose) return false;

        Spot = Spot with { Y = float.Lerp(Spot.Y, ground, 1 - MathF.Exp(-HeightCatchUp * seconds)) };
        return true;
    }

    // the view and its perspective together, for row vectors. The pixels are how many of the screen's there are to one of the
    // view's units
    internal Matrix4x4 ViewProjection(float width, float height, float pixels)
    {
        var position = Position;
        if (Mode is TerrainViewMode.Game)
        {
            // the map's pixels start on the screen's: half a pixel off, every one of them would be smeared over two
            var stretch = _heights?.Stretch ?? 1;
            var perPixel = Scale * pixels;
            var (across, down) = (MathF.Round(width * pixels) / perPixel, MathF.Round(height * pixels) / perPixel);
            var x = (MathF.Round((GameSpot.X - (across / 2)) * perPixel) / perPixel) + (across / 2);
            var row = (MathF.Round(((GameSpot.Z / stretch) - (down / 2)) * perPixel) / perPixel) + (down / 2);
            var spot = new Vector3(x, 0, row * stretch);
            return Matrix4x4.CreateLookAt(spot - (Forward * LandSize), spot, Vector3.UnitY) * Matrix4x4.CreateOrthographic(across, down, 1, LandSize * 2);
        }

        var target = Mode is TerrainViewMode.Walk ? position + Forward : Spot;
        var near = Mode is TerrainViewMode.Walk ? EyeHeight / 10 : Math.Max(5, Distance / 100);
        var landSize = _heights is null ? 0 : new Vector3(_heights.Width, (_heights.Max - _heights.Min) * _heights.UnitHeight, _heights.Depth).Length();
        var far = near + Vector3.Distance(position, Spot) + landSize + 100;
        return Matrix4x4.CreateLookAt(position, target, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, width / height, near, far);
    }

    // the ground under a spot of a view this big, null where there's none
    internal Vector3? Pick(float x, float y, float width, float height, float pixels, TerrainHeights heights)
    {
        if (width < 1 || height < 1 || !Matrix4x4.Invert(ViewProjection(width, height, pixels), out var back)) return null;

        var (across, up) = ((2 * x / width) - 1, 1 - (2 * y / height));
        var near = Vector4.Transform(new Vector4(across, up, 0, 1), back);
        var far = Vector4.Transform(new Vector4(across, up, 1, 1), back);
        return heights.Hit(new Vector3(near.X, near.Y, near.Z) / near.W, new Vector3(far.X, far.Y, far.Z) / far.W);
    }

    private void MoveSpot(float right, float ahead)
    {
        if (_heights is null) return;

        var forward = LevelForward;
        var x = Math.Clamp(Spot.X + (forward.X * ahead) - (forward.Y * right), 0, _heights.Width);
        var z = Math.Clamp(Spot.Z + (forward.Y * ahead) + (forward.X * right), 0, _heights.Depth);

        // nobody can stand where there's no land
        if (Mode is TerrainViewMode.Walk && float.IsNaN(_heights.GroundAt(x, z))) return;

        Spot = new Vector3(x, Spot.Y, z);
    }

    private void SettleHeight()
    {
        var ground = GroundUnderSpot();
        if (!float.IsNaN(ground)) Spot = Spot with { Y = ground };
    }

    private float GroundUnderSpot() => _heights?.GroundAt(Spot.X, Spot.Z) ?? float.NaN;

    #endregion
}
