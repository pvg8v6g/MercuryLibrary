using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class WalkBehindPage : Page
{
    public WalkBehindViewModel ViewModel { get; } = new();

    public WalkBehindPage()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = ViewModel.LoadAsync();
    }
}
