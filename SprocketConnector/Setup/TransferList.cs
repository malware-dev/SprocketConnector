using System.Collections.Generic;
using VRage.Game;

namespace SprocketConnector.Setup
{
    /// <summary>One side of a connector's setup: what it offers, or what it requests.</summary>
    public class TransferList
    {
        /// <summary>
        ///     Whether every item and gas moves except as the entries limit it; otherwise only the entries move, as they
        ///     limit it.
        /// </summary>
        public bool IsAllExcept;

        /// <summary>The list's entries, at most one per item or gas.</summary>
        public readonly List<TransferEntry> Entries = new List<TransferEntry>();

        /// <summary>Returns true if the list lets nothing move.</summary>
        public bool IsEmpty => !IsAllExcept && Entries.Count == 0;

        /// <summary>Returns the entry for the one item or gas <paramref name="what" />, or null where the list has none; kind entries are not looked at.</summary>
        public TransferEntry Find(MyDefinitionId what)
        {
            foreach (var entry in Entries)
            {
                if (!entry.IsKind && entry.What == what)
                    return entry;
            }

            return null;
        }

        /// <summary>Returns the entry for all of <paramref name="kind" />, or null where the list has none.</summary>
        public TransferEntry Find(ItemKind kind)
        {
            foreach (var entry in Entries)
            {
                if (entry.Kind == kind)
                    return entry;
            }

            return null;
        }

        /// <summary>Adds <paramref name="entry" /> where the list does not hold it already; a kind replaces the single entries of that kind.</summary>
        /// <remarks>For edits: they never put a whole kind and single items of it in one list, and an item of a kind held whole is not added. Reading a setup keeps what it finds.</remarks>
        public void Add(TransferEntry entry)
        {
            if (Holds(entry) || (!entry.IsKind && Find(ItemKinds.Of(entry.What)) != null))
                return;
            if (entry.IsKind)
                Entries.RemoveAll(held => !held.IsKind && ItemKinds.Of(held.What) == entry.Kind);
            Entries.Add(entry);
        }

        /// <summary>Returns true if the list has an entry naming the same item, gas or kind as <paramref name="entry" />.</summary>
        public bool Holds(TransferEntry entry)
        {
            foreach (var held in Entries)
            {
                if (held.SameAs(entry))
                    return true;
            }

            return false;
        }
    }
}
