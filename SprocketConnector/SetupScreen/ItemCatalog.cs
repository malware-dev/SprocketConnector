using System.Collections.Generic;
using Sandbox.Definitions;
using VRage.Game;
using SprocketConnector.Setup;

namespace SprocketConnector.SetupScreen
{
    /// <summary>Every item and gas in the game, modded ones included, sorted by kind and then by name.</summary>
    /// <remarks>Made once, on the first open of a setup screen, after the game has loaded every definition.</remarks>
    public class ItemCatalog
    {
        readonly List<CatalogEntry> _entries = new List<CatalogEntry>();
        readonly Dictionary<MyDefinitionId, CatalogEntry> _byId = new Dictionary<MyDefinitionId, CatalogEntry>();

        /// <summary>Initializes the catalog over <paramref name="named" />, each item or gas with the name players see.</summary>
        public ItemCatalog(IEnumerable<KeyValuePair<MyDefinitionId, string>> named)
        {
            foreach (var pair in named)
                Add(pair.Key, pair.Value);
            _entries.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : string.Compare(a.Name, b.Name, System.StringComparison.CurrentCultureIgnoreCase));
        }

        /// <summary>Returns a catalog of every real inventory item and every gas a tank block stores, of what the game has loaded.</summary>
        public static ItemCatalog FromGame()
        {
            var named = new List<KeyValuePair<MyDefinitionId, string>>();
            foreach (var item in MyDefinitionManager.Static.GetPhysicalItemDefinitions())
            {
                // The game's own marks for definitions that are no real inventory item, such as trees and retired items: hidden from its spawn menu.
                if (item.Public && item.Enabled && item.CanSpawnFromScreen)
                    named.Add(new KeyValuePair<MyDefinitionId, string>(item.Id, item.DisplayNameText));
            }

            // Only gases a tank block stores: the game defines gases no block holds, such as water.
            var stored = new HashSet<MyDefinitionId>();
            foreach (var definition in MyDefinitionManager.Static.GetAllDefinitions())
            {
                var tank = definition as MyGasTankDefinition;
                if (tank != null && tank.Public)
                    stored.Add(tank.StoredGasId);
            }

            foreach (var gas in MyDefinitionManager.Static.GetDefinitionsOfType<MyGasProperties>())
            {
                if (stored.Contains(gas.Id))
                    named.Add(new KeyValuePair<MyDefinitionId, string>(gas.Id, gas.DisplayNameText));
            }
            return new ItemCatalog(named);
        }

        /// <summary>Returns the name players see for <paramref name="what" />, an item or a gas, from the game's definitions, or null where the game has none.</summary>
        public static string GameName(MyDefinitionId what)
        {
            var definitions = MyDefinitionManager.Static;
            if (definitions == null)
                return null;
            MyPhysicalItemDefinition item;
            if (definitions.TryGetPhysicalItemDefinition(what, out item))
                return item.DisplayNameText;
            MyGasProperties gas;
            return definitions.TryGetDefinition(what, out gas) ? gas.DisplayNameText : null;
        }

        /// <summary>The entries, sorted by kind and then by name.</summary>
        public IReadOnlyList<CatalogEntry> Entries => _entries;

        /// <summary>Returns the entry for <paramref name="what" />, or null where the game no longer has it, as when its mod was removed.</summary>
        public CatalogEntry Find(MyDefinitionId what)
        {
            CatalogEntry entry;
            return _byId.TryGetValue(what, out entry) ? entry : null;
        }

        void Add(MyDefinitionId id, string name)
        {
            if (_byId.ContainsKey(id))
                return;
            var kind = ItemKinds.Of(id);
            var entry = new CatalogEntry
            {
                What = id,
                Name = string.IsNullOrEmpty(name) ? id.SubtypeName : name,
                Kind = kind,
                IsGas = kind == ItemKind.Gas,
                IsCounted = ItemKinds.IsCounted(kind)
            };
            _entries.Add(entry);
            _byId[id] = entry;
        }
    }
}
