using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class AnimationPage : Page
{
    public AnimationViewModel ViewModel { get; } = new();

    public AnimationPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ViewModel.OnLoadedAction();
    }
}
