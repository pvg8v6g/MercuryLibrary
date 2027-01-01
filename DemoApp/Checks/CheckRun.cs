namespace DemoApp.Checks;

/// <summary>What the app does when it's started with a job instead of a window. Everything it finds goes into files.</summary>
internal static class CheckRun
{
    public static bool IsAsked => Environment.GetCommandLineArgs() is [_, var first, ..] && first != "--tab";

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
                // the converted files and the test program's Assets: Tavren from the views its --near draws, and the proof scene
                case ["--scene", var game, var assets, var effect, _]:
                    await File.WriteAllLinesAsync(report, await SceneShots.RunAsync(game, assets, effect, to));
                    break;
                case ["--walks", var game, var assets, _]:
                    await SceneShots.WalksAsync(game, assets, to);
                    await File.WriteAllTextAsync(report, "Done.");
                    break;
                case ["--props", var game, var assets, _]:
                    await SceneShots.PropsAsync(game, assets, to);
                    await File.WriteAllTextAsync(report, "Done.");
                    break;
                // a TerrainView's pictures and effects on a flat canvas
                case ["--views", var assets, var effects, _]:
                    await File.WriteAllLinesAsync(report, await ViewShots.RunAsync(assets, effects, to));
                    break;
                // land from files that hold a map's heights and rock each
                case ["--land", var game, var assets, var lands, _]:
                    await File.WriteAllLinesAsync(report, await LandShots.RunAsync(game, assets, lands, to));
                    break;
                // water in a scene next to the same water on a flat canvas, and the flat one alone over the beds the first has drawn
                case ["--water", var game, var assets, _]:
                    await File.WriteAllLinesAsync(report, await WaterShots.RunAsync(game, assets, to));
                    break;
                case ["--flatwater", var beds, _]:
                    await FlatWater.RunAsync(beds, to);
                    await File.WriteAllTextAsync(report, "Done.");
                    break;
                // land in joined pieces, and the same in one piece
                case ["--borders", var assets, var lands, _]:
                    await File.WriteAllLinesAsync(report, await BorderShots.RunAsync(assets, lands, to));
                    break;
                // lamps and night, the sun, fog, smoke and waterfalls
                case ["--lights", var game, var assets, _]:
                    await File.WriteAllLinesAsync(report, await LightShots.RunAsync(game, assets, to));
                    break;
                // lights of the flat canvas, drawn while other canvases draw on the same graphics device
                case ["--flatlights", var game, var seconds, _]:
                    await File.WriteAllLinesAsync(report, await FlatLightShots.RunAsync(game, to, int.Parse(seconds)));
                    break;
                // a whole world with everything in it: how quick it is and what it needs
                case ["--world", var game, var assets, var lands, _]:
                    await File.WriteAllLinesAsync(report, await WorldShots.RunAsync(game, assets, lands, to));
                    break;
                // what an editor shows over land, what's under its pointer, and how quick land is while it's painted
                case ["--editor", var game, var assets, var lands, _]:
                    await File.WriteAllLinesAsync(report, await EditorShots.RunAsync(game, assets, lands, to));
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
