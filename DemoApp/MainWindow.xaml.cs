using Microsoft.UI.Xaml;

namespace DemoApp;

public sealed partial class MainWindow : Window
{
    // kept, or it may be gone before it goes off
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer? _timer;

    public MainViewModel ViewModel { get; } = new();

    public MainWindow()
    {
        InitializeComponent();
        this.Activated += (s, e) => ViewModel.OnActivatedAction?.Invoke();

        // --tab <header> opens on that tab, so a page can be looked at without clicking through. --then <header> goes to and
        // fro between the two every ten seconds, which shows what a page leaves behind and whether it comes back
        Open("--tab");
        if (!Environment.GetCommandLineArgs().Contains("--then")) return;

        _timer = DispatcherQueue.CreateTimer();
        (_timer.Interval, _timer.IsRepeating) = (TimeSpan.FromSeconds(10), true);
        var isAway = false;
        _timer.Tick += (_, _) => Open((isAway = !isAway) ? "--then" : "--tab");
        _timer.Start();
    }

    private void Open(string name)
    {
        var args = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(args, name);
        if (at < 0 || at + 1 >= args.Length) return;

        var tab = Tabs.TabItems.OfType<Microsoft.UI.Xaml.Controls.TabViewItem>().FirstOrDefault(x => Equals(x.Header, args[at + 1]));
        if (tab is not null) Tabs.SelectedItem = tab;
    }
}
