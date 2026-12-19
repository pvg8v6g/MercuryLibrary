using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class TerrainWaterPage : Page
{
    public TerrainWaterViewModel ViewModel { get; } = new();

    public TerrainWaterPage()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = ViewModel.LoadAsync();
    }
}
