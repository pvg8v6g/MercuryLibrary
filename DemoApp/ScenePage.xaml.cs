using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class ScenePage : Page
{
    public SceneViewModel ViewModel { get; } = new();

    public ScenePage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
