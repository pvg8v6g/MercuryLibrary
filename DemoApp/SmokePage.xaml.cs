using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class SmokePage : Page
{
    public SmokeViewModel ViewModel { get; } = new();

    public SmokePage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
