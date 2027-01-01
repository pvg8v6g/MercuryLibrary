namespace DemoApp.Checks;

/// <summary>What the app does when it's started with a job instead of a window. Everything it finds goes into files.</summary>
internal static class CheckRun
{
    public static bool IsAsked => Environment.GetCommandLineArgs().Length > 1;

    public static async Task RunAsync()
    {
        var args = Environment.GetCommandLineArgs()[1..];
        var to = Directory.CreateDirectory(args[^1]).FullName;
        var report = Path.Combine(to, "report.txt");
        try
        {
            switch (args)
            {
                // the 3D test program's Assets as .model and .motion files
                case ["--convert", var assets, _]:
                    await Task.Run(() => OldModels.Convert(assets, to));
                    await File.WriteAllTextAsync(report, "Done.");
                    break;
                case ["--files", var assets, _]:
                    await File.WriteAllLinesAsync(report, await Task.Run(() => FileChecks.Run(assets).ToList()));
                    break;
                default:
                    await File.WriteAllTextAsync(report, $"Nothing known by {string.Join(' ', args)}.");
                    break;
            }
        }
        catch (Exception e)
        {
            await File.WriteAllTextAsync(report, e.ToString());
        }
    }
}
