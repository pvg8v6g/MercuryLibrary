using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class DayNightPage : Page
{
    public DayNightViewModel ViewModel { get; } = new();

    public DayNightPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
