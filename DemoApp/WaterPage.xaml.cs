using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DemoApp;

public sealed partial class WaterPage : Page
{
    public WaterViewModel ViewModel { get; } = new();

    public WaterPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }

    private void OnCanvasPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Canvas).Position;
        ViewModel.SplashAt(point.X, point.Y);
    }
}
