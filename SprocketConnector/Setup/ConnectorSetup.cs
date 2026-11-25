using Mal.MdkModMixin.Network;
using System;
using System.Collections.Generic;
using VRage.Game;

namespace SprocketConnector.Setup
{
    /// <summary>A transfer setup: what a connector, or every connector of its setup group, offers and requests.</summary>
    public class ConnectorSetup
    {
        /// <summary>The most entries one list holds: far past any real setup, and it bounds what an untrusted one costs to read.</summary>
        /// <remarks>The picker adds no more than this; reading keeps no more.</remarks>
        public const int MostEntries = 200;

        /// <summary>The most bytes one stored entry of a real setup takes: a long modded item id, its limit and amount.</summary>
        public const int LongestEntry = 120;

        /// <summary>The most bytes a packed setup takes on the network: both lists full, every entry as long as a real one gets, as base 64.</summary>
        /// <remarks>
        ///     Kept under 64 KB, well under any limit the game may set on a mod's network message, which it does not document;
        ///     a setup travels whole. Measured as the network writes it, with <see cref="SizeOf" />.
        /// </remarks>
        public const int LongestSize = (2 * MostEntries * LongestEntry + 64) / 3 * 4 + 4;

        /// <summary>The most bytes a setup edited on the screen may take, leaving room for what travels with it, such as the group's name and the switches.</summary>
        public const int LongestDraft = LongestSize - 64;

        /// <summary>Returns how many bytes <paramref name="packed" />, a stored setup or view packed by <see cref="GameBinary" />, takes on the network.</summary>
        public static int SizeOf(string packed) => ByteData.SizeOfString(packed);

        /// <summary>The least amount of an ore or ingot the game moves, in kilograms: it keeps them to six decimals.</summary>
        public const double LeastAmount = 0.000001;

        /// <summary>What the connector offers to a docked construct.</summary>
        public readonly TransferList Offers = new TransferList();

        /// <summary>What the connector requests from a docked construct.</summary>
        public readonly TransferList Requests = new TransferList();

        /// <summary>Returns true if both lists are empty, so nothing is offered or requested.</summary>
        public bool IsEmpty => Offers.IsEmpty && Requests.IsEmpty;

        /// <summary>Returns a copy of the setup, which can be edited without touching this one.</summary>
        public ConnectorSetup Copy()
        {
            var copy = new ConnectorSetup();
            copy.Load(ToStored());
            return copy;
        }

        /// <summary>Returns the setup's lists in their stored form, with no group and the switches as a new connector has them.</summary>
        public StoredSetup ToStored() => new StoredSetup
        {
            Offers = ToStored(Offers),
            Requests = ToStored(Requests)
        };

        static StoredList ToStored(TransferList list)
        {
            var stored = new StoredList { IsAllExcept = list.IsAllExcept, Entries = new List<StoredEntry>(list.Entries.Count) };
            foreach (var entry in list.Entries)
            {
                stored.Entries.Add(new StoredEntry
                {
                    What = entry.IsKind ? default(VRage.ObjectBuilders.SerializableDefinitionId) : (VRage.ObjectBuilders.SerializableDefinitionId)entry.What,
                    IsKind = entry.IsKind,
                    Kind = entry.Kind ?? default(ItemKind),
                    Limit = entry.Limit,
                    Amount = entry.Amount
                });
            }

            return stored;
        }

        /// <summary>Replaces this setup's lists with those <paramref name="stored" /> holds, or empties them where it is null or holds none.</summary>
        /// <remarks>
        ///     What it holds may come from an untrusted machine: the result keeps the bounds the screen keeps, known limits, kinds
        ///     and item types only, amounts bounded as the screen bounds them, no total in an all-except list, and no more than
        ///     MostEntries entries a list.
        /// </remarks>
        public void Load(StoredSetup stored)
        {
            Clear();
            if (stored == null)
                return;
            Load(Offers, stored.Offers);
            Load(Requests, stored.Requests);
            EndTotals(Offers);
            EndTotals(Requests);
        }

        static void Load(TransferList list, StoredList stored)
        {
            if (stored == null)
                return;
            list.IsAllExcept = stored.IsAllExcept;
            if (stored.Entries == null)
                return;
            foreach (var entry in stored.Entries)
            {
                if (list.Entries.Count >= MostEntries)
                    return;
                var read = Read(entry);
                // Kept as found, a single item beside its kind included: which kind an item is can hang on the mods loaded now.
                if (read != null && !list.Holds(read))
                    list.Entries.Add(read);
            }
        }

        static TransferEntry Read(StoredEntry stored)
        {
            if (stored == null || !Enum.IsDefined(typeof(EntryLimit), stored.Limit)
                || double.IsNaN(stored.Amount) || double.IsInfinity(stored.Amount) || stored.Amount < 0)
                return null;
            if (stored.IsKind)
                return Enum.IsDefined(typeof(ItemKind), stored.Kind) ? new TransferEntry { Kind = stored.Kind, Limit = EntryLimit.None } : null;
            MyDefinitionId what;
            if (stored.What.TypeIdString == null || !MyDefinitionId.TryParse(stored.What.TypeIdString, stored.What.SubtypeName ?? "", out what))
                return null;
            var entry = new TransferEntry { What = what, Limit = stored.Limit, Amount = stored.Amount };
            Bound(entry);
            return entry;
        }

        // An all-except list names what is held back, and has no total: the screen turns one into None, and so does reading.
        static void EndTotals(TransferList list)
        {
            if (!list.IsAllExcept)
                return;
            foreach (var entry in list.Entries)
            {
                if (entry.Limit != EntryLimit.Total)
                    continue;
                entry.Limit = EntryLimit.None;
                entry.Amount = 0;
            }
        }

        // As the screen bounds an amount: a gas's stock level is a fill percentage, no more than full, and an item counted
        // rather than weighed, or a gas's total in litres, is a whole number.
        static void Bound(TransferEntry entry)
        {
            var kind = ItemKinds.Of(entry.What);
            // None has no amount, as the screen keeps it.
            if (entry.Limit == EntryLimit.None)
                entry.Amount = 0;
            // A total is at least its least: one counted item, or the least of an ore or ingot the game moves. What is left of
            // one counted down is never below that (TransferRules.CountDown removes it first), so a remainder is kept as saved.
            if (entry.Limit == EntryLimit.Total && (ItemKinds.IsCounted(kind) || kind == ItemKind.Gas) && entry.Amount < 1)
                entry.Amount = 1;
            else if (entry.Limit == EntryLimit.Total && entry.Amount < LeastAmount)
                entry.Amount = LeastAmount;
            if (kind == ItemKind.Gas && entry.Limit == EntryLimit.Stock)
                entry.Amount = Math.Min(entry.Amount, 100);
            else if (kind == ItemKind.Gas || ItemKinds.IsCounted(kind))
                entry.Amount = Math.Round(entry.Amount);
        }

        /// <summary>Returns true if this setup's lists hold what <paramref name="other" />'s hold, in any order.</summary>
        public bool HasSameLists(ConnectorSetup other) => IsSame(Offers, other.Offers) && IsSame(Requests, other.Requests);

        static bool IsSame(TransferList a, TransferList b)
        {
            if (a.IsAllExcept != b.IsAllExcept || a.Entries.Count != b.Entries.Count)
                return false;
            foreach (var entry in a.Entries)
            {
                var match = entry.IsKind ? b.Find(entry.Kind.Value) : b.Find(entry.What);
                if (match == null || match.IsKind != entry.IsKind || match.Limit != entry.Limit || match.Amount != entry.Amount)
                    return false;
            }

            return true;
        }

        /// <summary>Removes every entry, and sets both lists to only these.</summary>
        public void Clear()
        {
            Offers.IsAllExcept = false;
            Offers.Entries.Clear();
            Requests.IsAllExcept = false;
            Requests.Entries.Clear();
        }

        /// <summary>
        ///     Gives every total in this setup, sent from a setup screen, that the player left as <paramref name="shown" /> showed
        ///     it the value <paramref name="current" /> holds now, removing it where it was used up meanwhile.
        /// </summary>
        /// <remarks>
        ///     The server counts totals down while a screen is open, and the screen sends its lists back as they were shown
        ///     (Mal, 2026-11-24: totals left unedited keep the server's value). A total the player changed or added keeps the
        ///     player's value.
        /// </remarks>
        public void KeepCounted(ConnectorSetup shown, ConnectorSetup current) => KeepCounted(new[] { shown }, current);

        /// <summary>As <see cref="KeepCounted(ConnectorSetup, ConnectorSetup)" />, where the screen may have been shown any of <paramref name="shown" />.</summary>
        /// <remarks>An ask answered twice, as under lag, shows the server's setup twice; the window was made from either.</remarks>
        public void KeepCounted(IList<ConnectorSetup> shown, ConnectorSetup current)
        {
            KeepCounted(Offers, shown, setup => setup.Offers, current.Offers);
            KeepCounted(Requests, shown, setup => setup.Requests, current.Requests);
        }

        static void KeepCounted(TransferList sent, IList<ConnectorSetup> shown, Func<ConnectorSetup, TransferList> listOf, TransferList current)
        {
            for (var i = sent.Entries.Count - 1; i >= 0; i--)
            {
                var entry = sent.Entries[i];
                if (entry.IsKind || entry.Limit != EntryLimit.Total || !WasShown(entry, shown, listOf))
                    continue;
                var now = current.Find(entry.What);
                if (now != null && now.Limit == EntryLimit.Total)
                    entry.Amount = now.Amount;
                else
                    sent.Entries.RemoveAt(i);
            }
        }

        // Whether entry is a total exactly as one of the setups shown held it: left alone by the player.
        static bool WasShown(TransferEntry entry, IList<ConnectorSetup> shown, Func<ConnectorSetup, TransferList> listOf)
        {
            foreach (var setup in shown)
            {
                var was = listOf(setup).Find(entry.What);
                if (was != null && was.Limit == EntryLimit.Total && was.Amount == entry.Amount)
                    return true;
            }

            return false;
        }
    }
}
