using SprocketConnector.Setup;
using VRage.Game;

namespace SprocketConnector.SetupScreen
{
    /// <summary>One item or gas the picker offers, with its name and kind.</summary>
    public class CatalogEntry
    {
        /// <summary>The item or gas, by definition id.</summary>
        public MyDefinitionId What;

        /// <summary>The name players see, in their own language.</summary>
        public string Name;

        /// <summary>The kind the entry belongs to, and is listed under.</summary>
        public ItemKind Kind;

        /// <summary>Whether the entry is a gas, measured in litres and fill percentage rather than counted.</summary>
        public bool IsGas;

        /// <summary>Whether amounts of the entry are whole numbers: false for ores and ingots, which are weighed.</summary>
        public bool IsCounted;
    }
}
