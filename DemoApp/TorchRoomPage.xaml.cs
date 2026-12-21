using Microsoft.UI.Xaml.Controls;

namespace DemoApp;

public sealed partial class TorchRoomPage : Page
{
    public TorchRoomViewModel ViewModel { get; } = new();

    public TorchRoomPage()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = ViewModel.LoadAsync();
    }
}
