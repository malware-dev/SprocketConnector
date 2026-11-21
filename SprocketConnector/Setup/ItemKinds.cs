using Sandbox.Common.ObjectBuilders.Definitions;
using Sandbox.Definitions;
using VRage.Game;
using VRage.Game.ObjectBuilders.Definitions;
using VRage.ObjectBuilders;

namespace SprocketConnector.Setup
{
    /// <summary>The kind each item or gas belongs to.</summary>
    public static class ItemKinds
    {
        /// <summary>Returns the kind <paramref name="what" /> belongs to, by its type, so a modded item falls in its type's kind.</summary>
        /// <remarks>
        ///     Tools and weapons share a type; a weapon is told by its definition, which is a weapon item definition, as a hand
        ///     weapon's must be to fire. Reads the game's definitions, so it is called once they are loaded.
        /// </remarks>
        public static ItemKind Of(MyDefinitionId what)
        {
            var kind = Of(what.TypeId);
            MyPhysicalItemDefinition definition;
            // Asked with Try: an item of a mod since removed has no definition, and is taken as a tool.
            if (kind == ItemKind.Tool && MyDefinitionManager.Static != null && MyDefinitionManager.Static.TryGetPhysicalItemDefinition(what, out definition)
                && definition is MyWeaponItemDefinition)
                return ItemKind.Weapon;
            return kind;
        }

        static ItemKind Of(MyObjectBuilderType type)
        {
            if (type == typeof(MyObjectBuilder_GasProperties))
                return ItemKind.Gas;
            if (type == typeof(MyObjectBuilder_Ore))
                return ItemKind.Ore;
            if (type == typeof(MyObjectBuilder_Ingot))
                return ItemKind.Ingot;
            if (type == typeof(MyObjectBuilder_Component))
                return ItemKind.Component;
            if (type == typeof(MyObjectBuilder_AmmoMagazine))
                return ItemKind.Ammo;
            if (type == typeof(MyObjectBuilder_PhysicalGunObject))
                return ItemKind.Tool;
            if (type == typeof(MyObjectBuilder_OxygenContainerObject) || type == typeof(MyObjectBuilder_GasContainerObject))
                return ItemKind.Bottle;
            if (type == typeof(MyObjectBuilder_ConsumableItem))
                return ItemKind.Consumable;
            return ItemKind.Other;
        }

        /// <summary>Returns true if items of <paramref name="kind" /> are counted rather than weighed: false for ores and ingots.</summary>
        public static bool IsCounted(ItemKind kind) => kind != ItemKind.Ore && kind != ItemKind.Ingot;
    }
}
