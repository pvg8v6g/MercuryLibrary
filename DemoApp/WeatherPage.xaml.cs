using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class WeatherPage : Page
{
    public WeatherViewModel ViewModel { get; } = new();

    public WeatherPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
