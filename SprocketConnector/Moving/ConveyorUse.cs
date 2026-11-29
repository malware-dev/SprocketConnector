using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces;
using VRage.Game.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>Whether a block lets items move through its inventories by conveyor, as its "Use conveyor system" switch says.</summary>
    /// <remarks>
    ///     The game's conveyor check for a transfer ignores the switch, so every move asks here before each transfer (Mal,
    ///     2026-11-26: respected for any of the mod's moves). A block with no such switch, as a cargo container, uses them.
    /// </remarks>
    public static class ConveyorUse
    {
        // The switch's terminal property id, as the game names it on every block that has one (the game's sources, 2026-11-26).
        const string PropertyId = "UseConveyor";

        // Each block type's switch, or null where it has none: a terminal property is the type's, the same for every block of
        // it all session, and looking it up by name walks the type's controls. Static, as the game's terminal controls are.
        static readonly Dictionary<Type, ITerminalProperty<bool>> SwitchOf = new Dictionary<Type, ITerminalProperty<bool>>();

        /// <summary>Returns true if the block holding <paramref name="inventory" /> lets items move through it by conveyor.</summary>
        public static bool IsOn(IMyInventory inventory)
        {
            var block = inventory.Owner as IMyTerminalBlock;
            if (block == null)
                return true;
            ITerminalProperty<bool> property;
            var type = block.GetType();
            if (!SwitchOf.TryGetValue(type, out property))
            {
                property = block.GetProperty(PropertyId)?.As<bool>();
                SwitchOf[type] = property;
            }

            return property == null || property.GetValue(block);
        }
    }
}
