using System;
using System.Collections.Generic;
using System.Globalization;
using Lumel;
using Lumel.Controls;
using Lumel.Input;
using SprocketConnector.Setup;

namespace SprocketConnector.SetupScreen
{
    /// <summary>One page of the setup screen: an offer or request list, with its mode, its entries sorted and searchable, and adding them.</summary>
    public partial class ListColumn
    {
        readonly TransferList _list;
        readonly ItemCatalog _catalog;
        readonly bool _isOffer;
        readonly Action _changed;
        readonly Action<TransferList, Action<IReadOnlyList<TransferEntry>>> _pick;
        readonly List<KeyValuePair<string, Element>> _rows = new List<KeyValuePair<string, Element>>();    // each shown row by its name, for the search

        /// <summary>
        ///     Initializes the page for <paramref name="list" />, an offer list where <paramref name="isOffer" />; <paramref name="changed" />
        ///     runs after each edit, and <paramref name="pick" /> opens the picker for the list, calling back with what was picked.
        /// </summary>
        public ListColumn(TransferList list, ItemCatalog catalog, bool isOffer, Action changed, Action<TransferList, Action<IReadOnlyList<TransferEntry>>> pick)
        {
            _list = list;
            _catalog = catalog;
            _isOffer = isOffer;
            _changed = changed;
            _pick = pick;
            CreateView(isOffer);
            _mode.Command = new RelayCommand(ToggleMode);
            _add.Command = new RelayCommand(() => _pick(_list, Add));
            _search.Edited += Filter;
            Show();
        }

        /// <summary>Shows the list as it stands, after a change from elsewhere.</summary>
        public void Show()
        {
            _mode.IsOn = _list.IsAllExcept;
            _entries.Children.Clear();
            var sorted = new List<TransferEntry>(_list.Entries);
            sorted.Sort(Compare);
            _rows.Clear();
            foreach (var entry in sorted)
            {
                var held = entry;
                var name = ShownName(entry);
                Element row = entry.IsKind ? KindRow(Symbols.MarkOf(entry.Kind.Value), name, new RelayCommand(() => Remove(held))) : (Element)ItemRow(entry);
                _rows.Add(new KeyValuePair<string, Element>(name, row));
                _entries.Children.Add(row);
            }

            Filter();
        }

        void Filter()
        {
            var search = _search.Text ?? "";
            var compare = CultureInfo.CurrentCulture.CompareInfo;
            foreach (var row in _rows)
                row.Value.IsVisible = search.Length == 0 || compare.IndexOf(row.Key, search, CompareOptions.IgnoreCase) >= 0;
        }
        // Alphabetical by the name shown, "All ingots" included.
        int Compare(TransferEntry a, TransferEntry b) => string.Compare(ShownName(a), ShownName(b), StringComparison.CurrentCultureIgnoreCase);

        string ShownName(TransferEntry entry) => entry.IsKind ? KindNames.AllOf(entry.Kind.Value) : NameOf(entry);

        EntryRow ItemRow(TransferEntry entry)
        {
            // Measured by the item's kind, as reading a setup bounds it, so an item whose mod is gone keeps its units too.
            var kind = ItemKinds.Of(entry.What);
            return new EntryRow(entry, NameOf(entry), Symbols.IconOf(entry.What), Symbols.MarkOf(entry.What), kind == ItemKind.Gas, ItemKinds.IsCounted(kind), _isOffer,
                _list.IsAllExcept, _changed, Remove);
        }

        // The catalog leaves out items the game hides from its spawn menu, which a saved setup may still name: their name is
        // taken from the game's definitions, and only an item the game no longer has is missing.
        string NameOf(TransferEntry entry) =>
            _catalog.Find(entry.What)?.Name ?? ItemCatalog.GameName(entry.What) ?? Texts.Fill("SprocketConnector.Setup.Missing", "name", entry.What.SubtypeName);

        // The rows are made again, as each mode offers its own choices of limit.
        void ToggleMode()
        {
            _list.IsAllExcept = !_list.IsAllExcept;
            if (_list.IsAllExcept)
                HoldBackTotals();
            Show();
            _changed();
        }

        // An all-except list has no totals: an entry that had one is held back whole.
        void HoldBackTotals()
        {
            foreach (var entry in _list.Entries)
            {
                if (entry.Limit != EntryLimit.Total)
                    continue;
                entry.Limit = EntryLimit.None;
                entry.Amount = 0;
            }
        }

        void Add(IReadOnlyList<TransferEntry> picked)
        {
            foreach (var entry in picked)
                _list.Add(entry);

            Show();
            _changed();
        }

        void Remove(TransferEntry entry)
        {
            _list.Entries.Remove(entry);
            Show();
            _changed();
        }
    }
}
