using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class FallsPage : Page
{
    public FallsViewModel ViewModel { get; } = new();

    public FallsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
