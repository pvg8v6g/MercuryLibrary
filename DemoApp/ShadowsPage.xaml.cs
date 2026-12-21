using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class ShadowsPage : Page
{
    public ShadowsViewModel ViewModel { get; } = new();

    public ShadowsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = ViewModel.LoadAsync();
    }
}
