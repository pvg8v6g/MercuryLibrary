using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class WaterPage : Page
{
    public WaterViewModel ViewModel { get; } = new();

    public WaterPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
