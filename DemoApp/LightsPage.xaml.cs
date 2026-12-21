using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class LightsPage : Page
{
    public LightsViewModel ViewModel { get; } = new();

    public LightsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = ViewModel.LoadAsync();
    }
}
