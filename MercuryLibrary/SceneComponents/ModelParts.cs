using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;

namespace MercuryLibrary.SceneComponents;

/// <summary>A <see cref="LoadedModel"/>'s triangles on the graphics card. They're made on another thread.</summary>
internal sealed class ModelParts(IntPtr device, LoadedModel model) : IDisposable
{
    private readonly Task<(IntPtr Points, IntPtr Corners)> _made = Task.Run(() =>
    {
        var file = model.File;
        return file.Points.Length == 0 || file.Corners.Length == 0
            ? (IntPtr.Zero, IntPtr.Zero)
            : (D3D11.CreateBuffer<ModelPoint>(device, file.Points, D3D11.BindVertices, D3D11.UsageImmutable), D3D11.CreateBuffer<uint>(device, file.Corners, D3D11.BindIndices, D3D11.UsageImmutable));
    });

    public IReadOnlyList<ModelPart> Parts { get; } = model.File.Points.Length == 0 ? [] : [.. model.File.Parts.Where(x => x.CornerCount > 0)];

    // the last frame it was in or near the view
    public long Used { get; set; }

    public void Set(IntPtr context)
    {
        var (points, corners) = _made.GetAwaiter().GetResult();
        D3D11.SetPoints(context, 0, points, (uint) Marshal.SizeOf<ModelPoint>());
        D3D11.SetCorners(context, corners);
    }

    // the device has to outlive what's being made on it
    public void Dispose()
    {
        var (points, corners) = _made.GetAwaiter().GetResult();
        D3D11.Release(ref points);
        D3D11.Release(ref corners);
    }
}
