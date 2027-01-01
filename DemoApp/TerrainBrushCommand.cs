using System.Windows.Input;
using MercuryLibrary.TerrainComponents;

namespace DemoApp;

/// <summary>
/// Hands what the brush of a TerrainView does to a view model.
/// </summary>
public class TerrainBrushCommand(Action<TerrainBrushPoint> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter)
    {
        if (parameter is TerrainBrushPoint point) execute(point);
    }
}
