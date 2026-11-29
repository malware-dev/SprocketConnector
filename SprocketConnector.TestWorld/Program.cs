using Mal.SeScenario.Worlds;

namespace SprocketConnector.TestWorld;

/// <summary>Writes the empty world Sprocket Connector's game tests run in (SprocketConnector.GameTests), from an untouched empty world the game saved.</summary>
public static class Program
{
    // The world's name, under the generated prefix so a later run may replace it; the runner is pointed at its folder.
    static readonly string Name = World.ScenarioName("Sprocket Connector", "Game Test");

    // The mod has no Workshop item yet: the world names it by this placeholder, which Run-GameTests.ps1 -WorkshopId 1 points at
    // the packed build as a local mod before the client starts, so it is never looked up.
    const ulong PlaceholderWorkshopId = 1;

    // The world the tests with Sprocket run in: the same, with Sprocket's local Bleeding Edge build loaded beside the mod.
    static readonly string WithSprocketName = World.ScenarioName("Sprocket Connector", "Game Test With Sprocket");

    // Sprocket's Bleeding Edge build, by its folder in the run's Mods folder.
    const string SprocketFolder = "Sprocket Automation (Bleeding Edge)";

    /// <summary>Reads the template world in the first argument and writes the game test world into the folder in the second; --replace writes over the one written before, and --sprocket writes the world with Sprocket instead.</summary>
    public static int Main(string[] args)
    {
        var replace = args.Contains("--replace");
        var withSprocket = args.Contains("--sprocket");
        var paths = args.Where(a => a != "--replace" && a != "--sprocket").ToArray();
        if (paths.Length != 2)
        {
            Console.Error.WriteLine("Usage: SprocketConnector.TestWorld <template world folder> <worlds folder> [--replace] [--sprocket]");
            return 1;
        }

        var world = World.Load(paths[0]);
        world.Name = withSprocket ? WithSprocketName : Name;
        // The mod requires Maltek Symbols for its marks and, through Lumel, Space Engineers Font Styles.
        var mods = new List<Mod>
        {
            Mod.Workshop(PlaceholderWorkshopId, "Malware's Connector Exchange"), Mod.Workshop(3807241468, "Maltek Symbols"),
            Mod.Workshop(3814731076, "Space Engineers Font Styles")
        };
        if (withSprocket)
            mods.Add(Mod.Local(SprocketFolder));
        world.UseMods(mods.ToArray());
        world.Set("GameMode", "Creative");
        // Nothing spawns but what the tests place.
        world.StopSpawning();
        world.Set("EnvironmentHostility", "SAFE");
        // A test world is started afresh for every run, never saved over by the game.
        world.Set("AutoSaveInMinutes", 0);
        world.RemoveGrids();
        var folder = Path.Combine(paths[1], world.Name);
        world.Save(folder, replace);
        Console.WriteLine("Wrote " + folder);
        return 0;
    }
}
