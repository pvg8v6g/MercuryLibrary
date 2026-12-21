using Microsoft.UI.Xaml;

namespace DemoApp;

public sealed partial class MainWindow : Window
{
    public MainViewModel ViewModel { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
        this.Activated += (s, e) => ViewModel.OnActivatedAction?.Invoke();

        // --tab <header> opens on that tab, so a page can be looked at without clicking through
        var args = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(args, "--tab");
        if (at >= 0 && at + 1 < args.Length)
        {
            var tab = Tabs.TabItems.OfType<Microsoft.UI.Xaml.Controls.TabViewItem>().FirstOrDefault(x => Equals(x.Header, args[at + 1]));
            if (tab is not null) Tabs.SelectedItem = tab;
        }
    }
}
