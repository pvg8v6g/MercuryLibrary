using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class DistortionsPage : Page
{
    public DistortionsViewModel ViewModel { get; } = new();

    public DistortionsPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
