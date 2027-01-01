using System.Runtime.InteropServices;
using MercuryLibrary.Direct3D;
using MercuryLibrary.TerrainComponents;

namespace MercuryLibrary.SceneComponents;

/// <summary>A <see cref="LoadedModel"/> on the graphics card. The pictures belong to whoever made it.</summary>
internal sealed class ModelParts : IDisposable
{
    private IntPtr _points;
    private IntPtr _corners;

    public ModelParts(IntPtr device, LoadedModel model, Func<TerrainImage?, bool, IntPtr> picture)
    {
        var file = model.File;
        if (file.Points.Length == 0 || file.Corners.Length == 0) return;

        _points = D3D11.CreateBuffer<ModelPoint>(device, file.Points, D3D11.BindVertices, D3D11.UsageImmutable);
        _corners = D3D11.CreateBuffer<uint>(device, file.Corners, D3D11.BindIndices, D3D11.UsageImmutable);
        Parts = [.. file.Parts.Where(x => x.CornerCount > 0).Select(x => new Part(x, picture(model.Pictures.GetValueOrDefault(x.Colours), true), picture(model.Pictures.GetValueOrDefault(x.Bumps), false)))];
    }

    public sealed record Part(ModelPart Made, IntPtr Colours, IntPtr Bumps);

    public IReadOnlyList<Part> Parts { get; } = [];

    // the last frame it was drawn in
    public long Used { get; set; }

    public void Set(IntPtr context)
    {
        D3D11.SetPoints(context, 0, _points, (uint) Marshal.SizeOf<ModelPoint>());
        D3D11.SetCorners(context, _corners);
    }

    public void Dispose()
    {
        D3D11.Release(ref _points);
        D3D11.Release(ref _corners);
    }
}
