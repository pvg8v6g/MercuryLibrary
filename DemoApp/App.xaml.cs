using DemoApp.Checks;
using Microsoft.UI.Xaml;

namespace DemoApp;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (CheckRun.IsAsked)
        {
            _ = CheckAsync();
            return;
        }

        m_window = new MainWindow();
        m_window.Activate();
    }

    private async Task CheckAsync()
    {
        await CheckRun.RunAsync();
        Exit();
    }

    private Window? m_window;
}
