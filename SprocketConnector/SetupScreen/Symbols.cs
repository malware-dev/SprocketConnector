using Lumel.Images;
using SprocketConnector.Setup;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace SprocketConnector.SetupScreen
{
    /// <summary>The marks and icons the setup screen draws: symbols in place of words on its buttons, and items' own icons.</summary>
    public static class Symbols
    {
        /// <summary>The font every mark here is drawn in.</summary>
        /// <remarks>Declared by the Maltek Symbols mod, which a world must load beside this mod for these to draw.</remarks>
        public const string Font = "MaltekSymbols";

        /// <summary>A cross: closing the window, as Sprocket's windows close.</summary>
        /// <remarks>Its character in Maltek Symbols, from art/symbols/build_font.py there.</remarks>
        public const string Close = "x";

        /// <summary>A bin: removing an entry.</summary>
        /// <remarks>Its character in Maltek Symbols, from art/symbols/build_font.py there.</remarks>
        public const string Delete = "d";

        /// <summary>Returns the mark of a whole <paramref name="kind" />, its character in Maltek Symbols.</summary>
        /// <remarks>Characters from art/symbols/build_font.py in Maltek Symbols, drawn from the game's inventory filter icons.</remarks>
        public static string MarkOf(ItemKind kind)
        {
            switch (kind)
            {
                case ItemKind.Gas:
                    return "~";
                case ItemKind.Ore:
                    return "O";
                case ItemKind.Ingot:
                    return "M";
                case ItemKind.Component:
                    return "X";
                case ItemKind.Ammo:
                    return "Z";
                case ItemKind.Tool:
                    return "Y";
                case ItemKind.Weapon:
                    return "z";
                case ItemKind.Bottle:
                    return "|";
                case ItemKind.Consumable:
                    return "Q";
                default:
                    return "N";
            }
        }
        /// <summary>Returns the item's own icon, drawn by the game from its definition id, or null for a gas, which has a mark instead.</summary>
        /// <remarks>The game's screen-space sprites take an item's definition id as text and draw its icon; it makes no such sprite for a gas.</remarks>
        public static Sprite IconOf(MyDefinitionId what) =>
            ItemKinds.Of(what) == ItemKind.Gas ? null : new Sprite(MyStringId.GetOrCompute(what.ToString()), Vector2.Zero);

        /// <summary>Returns the mark drawn in place of an icon for <paramref name="what" />: hydrogen's and oxygen's own, the gas mark for another gas, or null for an item.</summary>
        /// <remarks>Characters from art/symbols/build_font.py in Maltek Symbols.</remarks>
        public static string MarkOf(MyDefinitionId what)
        {
            if (ItemKinds.Of(what) != ItemKind.Gas)
                return null;
            if (what.SubtypeName == "Hydrogen")
                return "1";
            return what.SubtypeName == "Oxygen" ? "8" : MarkOf(ItemKind.Gas);
        }
    }
}
