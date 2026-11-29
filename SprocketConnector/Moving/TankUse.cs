using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ObjectBuilders.Definitions;

namespace SprocketConnector.Moving
{
    /// <summary>What a gas tank holds, and whether it may give or take gas now, as the game's own rules for tanks say.</summary>
    /// <remarks>
    ///     The game lets a tank store gas only while it is on, working, powered and whole, and an oxygen tank only where the
    ///     world's Oxygen setting is on; a stockpiling tank fills but never gives (its sources, 2026-11-27). Setting a tank's
    ///     level ignores all of that, so every gas move asks here first (Mal, 2026-11-26: "respect stockpile and on/off").
    /// </remarks>
    public static class TankUse
    {
        static readonly MyDefinitionId Oxygen = new MyDefinitionId(typeof(MyObjectBuilder_GasProperties), "Oxygen");

        /// <summary>Returns the gas <paramref name="tank" /> stores, or null where its definition names none.</summary>
        public static MyDefinitionId? GasOf(IMyGasTank tank)
        {
            var definition = tank.SlimBlock?.BlockDefinition as MyGasTankDefinition;
            return definition?.StoredGasId;
        }

        /// <summary>Returns true if <paramref name="tank" />, storing <paramref name="gas" />, may take gas now.</summary>
        public static bool Takes(IMyGasTank tank, MyDefinitionId gas) =>
            tank.IsWorking && tank.Enabled && tank.IsFunctional && !tank.MarkedForClose && tank.Capacity > 0
            && (gas != Oxygen || MyAPIGateway.Session.SessionSettings.EnableOxygen);

        /// <summary>Returns true if <paramref name="tank" />, storing <paramref name="gas" />, may give gas now.</summary>
        public static bool Gives(IMyGasTank tank, MyDefinitionId gas) => !tank.Stockpile && Takes(tank, gas);

        /// <summary>Returns the litres <paramref name="tank" /> holds.</summary>
        public static double Held(IMyGasTank tank) => tank.FilledRatio * tank.Capacity;
    }
}
