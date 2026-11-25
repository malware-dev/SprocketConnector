namespace SprocketConnector.Setup
{
    /// <summary>A kind of item or gas, as a whole-kind entry names it and the picker groups by it, in the picker's order.</summary>
    /// <remarks>Stored by number in the block's saved setup: a value's number never changes once released.</remarks>
    public enum ItemKind
    {
        /// <summary>Gases, such as hydrogen and oxygen.</summary>
        Gas,

        /// <summary>Ores, ice and stone included.</summary>
        Ore,

        /// <summary>Ingots, gravel included.</summary>
        Ingot,

        /// <summary>Components.</summary>
        Component,

        /// <summary>Ammunition magazines.</summary>
        Ammo,

        /// <summary>Hand tools: welders, grinders and drills.</summary>
        Tool,

        /// <summary>Hand weapons: pistols, rifles, launchers and the flare gun.</summary>
        Weapon,

        /// <summary>Oxygen and hydrogen bottles.</summary>
        Bottle,

        /// <summary>Food, drink and medical items.</summary>
        Consumable,

        /// <summary>Every item of a type no other kind names, such as packages, datapads and credits.</summary>
        Other
    }
}
