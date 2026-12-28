using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class Terrain3DPage : Page
{
    public Terrain3DViewModel ViewModel { get; } = new();

    public Terrain3DPage()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = ViewModel.LoadAsync();
    }

    private void OnResetCamera(object sender, RoutedEventArgs e) => View.ResetCamera();
}
