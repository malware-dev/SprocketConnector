using System;
using System.Globalization;
using Sandbox.ModAPI;
using VRage.Game.ModAPI.Ingame.Utilities;
using VRage.Utils;

namespace SprocketConnector.Moving
{
    /// <summary>The server's settings for moving items, which a server admin may change in the world's storage or in the game.</summary>
    /// <remarks>
    ///     Persisted: ConnectorExchange.ini in the mod's storage of the world, a [Moving] section with millisecondsPerTick, a
    ///     number from 0.1 to 16. Read on the server as the world loads, and written there with every setting it lacks, so an
    ///     admin finds the file with its defaults; written again as an admin changes a setting in the game.
    /// </remarks>
    public class MovingSettings
    {
        // Persisted: the file, its section and its keys.
        const string File = "ConnectorExchange.ini";
        const string Section = "Moving";
        const string BudgetKey = "millisecondsPerTick";

        /// <summary>The milliseconds of a tick moving may take where no admin has set it.</summary>
        /// <remarks>
        ///     A transfer's conveyor search at a base of 1600 containers took 0.6 ms (performance game test, 2026-11-26): at 1 ms,
        ///     40 ships docked at it at once were filled in 15 seconds at 1.3 ms a tick.
        /// </remarks>
        public const double DefaultMillisecondsPerTick = 1;

        /// <summary>The fewest milliseconds of a tick an admin may give moving.</summary>
        public const double LeastMillisecondsPerTick = 0.1;

        /// <summary>The most milliseconds of a tick an admin may give moving: a whole tick at 60 a second.</summary>
        public const double MostMillisecondsPerTick = 16;

        // The file as read, so a change writes back whatever else an admin put in it.
        MyIni _ini = new MyIni();

        /// <summary>How many milliseconds of a tick moving may take, all together, after its first step.</summary>
        public double MillisecondsPerTick { get; private set; } = DefaultMillisecondsPerTick;

        /// <summary>Returns <paramref name="milliseconds" /> within the least and most an admin may give moving.</summary>
        public static double Bounded(double milliseconds) => Math.Max(LeastMillisecondsPerTick, Math.Min(MostMillisecondsPerTick, milliseconds));

        /// <summary>Reads the settings from the world's storage, and writes back any it lacks; on the server only.</summary>
        public void Load()
        {
            var ini = new MyIni();
            var files = MyAPIGateway.Utilities;
            try
            {
                if (files.FileExistsInWorldStorage(File, typeof(MovingSettings)))
                {
                    string text;
                    using (var reader = files.ReadFileInWorldStorage(File, typeof(MovingSettings)))
                        text = reader.ReadToEnd();
                    if (!ini.TryParse(text))
                    {
                        MyLog.Default.WriteLineAndConsole("SprocketConnector: the world's " + File + " will not parse; the defaults hold");
                        return;
                    }
                }
            }
            catch (Exception trouble)
            {
                MyLog.Default.WriteLineAndConsole("SprocketConnector: the world's " + File + " will not open; the defaults hold - " + trouble.Message);
                return;
            }

            _ini = ini;
            var isComplete = ini.ContainsKey(Section, BudgetKey);
            MillisecondsPerTick = Bounded(ini.Get(Section, BudgetKey).ToDouble(DefaultMillisecondsPerTick));
            if (!isComplete)
                Write();
        }

        /// <summary>Sets how many milliseconds of a tick moving may take, within its bounds, and writes it to the world's storage; on the server only.</summary>
        public void ChangeMillisecondsPerTick(double milliseconds)
        {
            MillisecondsPerTick = Bounded(milliseconds);
            Write();
        }

        void Write()
        {
            _ini.Set(Section, BudgetKey, MillisecondsPerTick.ToString(CultureInfo.InvariantCulture));
            _ini.SetComment(Section, BudgetKey, " How many milliseconds of each tick the mod may spend moving items, from 0.1 to 16."
                + "\n More fills docked ships faster, at more cost to every tick while they fill. Read as the world loads;"
                + "\n an admin may also change it in the game, from a connector's terminal.");
            try
            {
                using (var writer = MyAPIGateway.Utilities.WriteFileInWorldStorage(File, typeof(MovingSettings)))
                    writer.Write(_ini.ToString());
            }
            catch (Exception trouble)
            {
                MyLog.Default.WriteLineAndConsole("SprocketConnector: the world's " + File + " will not save - " + trouble.Message);
            }
        }
    }
}
