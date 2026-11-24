using Mal.MdkModMixin.Network;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using VRage.Game;

namespace SprocketConnector.Setup
{
    /// <summary>A connector's transfer setup: what it offers and what it requests.</summary>
    public class ConnectorSetup
    {
        const int FormatVersion = 1;
        const string OffersWord = "offer";
        const string RequestsWord = "request";
        const string AllExceptWord = "except";
        const string KeepClearLine = "keep clear";
        const string ManualLine = "manual";
        const string KindPrefix = "kind:";

        /// <summary>The most entries one list holds: far past any real setup, and it bounds what an untrusted one costs to read.</summary>
        /// <remarks>The picker adds no more than this; reading keeps no more.</remarks>
        public const int MostEntries = 200;

        /// <summary>The longest a line of a real setup gets: the words, the amount, and a long modded item id.</summary>
        /// <remarks>In characters, and in bytes alike: ids are written as UTF-8, one byte a character for the plain letters ids use.</remarks>
        public const int LongestLine = 160;

        /// <summary>The most bytes a setup takes on the network: both lists full, every line as long as a real one gets.</summary>
        /// <remarks>
        ///     Kept under 64 KB, well under any limit the game may set on a mod's network message, which it does not document;
        ///     a setup travels whole. Measured as the network writes it, with <see cref="SizeOf" />.
        /// </remarks>
        public const int LongestSize = 2 * MostEntries * LongestLine + 64;

        /// <summary>The most bytes a setup edited on the screen may take, leaving room for what the server adds as it takes the lists, such as its own switch lines.</summary>
        public const int LongestDraft = LongestSize - 64;

        /// <summary>Returns how many bytes <paramref name="text" />, a setup as <see cref="Write" /> writes it, takes on the network.</summary>
        public static int SizeOf(string text) => ByteData.SizeOfString(text);

        /// <summary>The least amount of an ore or ingot the game moves, in kilograms: it keeps them to six decimals.</summary>
        public const double LeastAmount = 0.000001;

        string _unreadable;    // a setup saved in a newer format, kept word for word

        /// <summary>What the connector offers to a docked construct.</summary>
        public readonly TransferList Offers = new TransferList();

        /// <summary>What the connector requests from a docked construct.</summary>
        public readonly TransferList Requests = new TransferList();

        /// <summary>Whether whatever lands in the connector's own inventory is moved on to a nearby inventory of its construct.</summary>
        public bool KeepsClear;

        /// <summary>Whether the connector exchanges by itself as it locks; on unless turned off.</summary>
        public bool IsAutomatic = true;

        /// <summary>Returns true if the connector has no setup, and behaves as one without the mod.</summary>
        public bool IsEmpty => _unreadable == null && !KeepsClear && IsAutomatic && Offers.IsEmpty && Requests.IsEmpty;

        /// <summary>Returns whether <paramref name="which" /> is on.</summary>
        public bool Get(SetupSwitch which) => which == SetupSwitch.KeepClear ? KeepsClear : IsAutomatic;

        /// <summary>Turns <paramref name="which" /> on or off.</summary>
        public void Set(SetupSwitch which, bool on)
        {
            if (which == SetupSwitch.KeepClear)
                KeepsClear = on;
            else
                IsAutomatic = on;
        }

        /// <summary>Returns true if the setup was saved by a newer version of the mod, in a format this one cannot read.</summary>
        /// <remarks>It is kept and written back unchanged, moves nothing, and is not to be edited.</remarks>
        public bool IsUnreadable => _unreadable != null;

        /// <summary>Returns a copy of the setup, which can be edited without touching this one.</summary>
        public ConnectorSetup Copy()
        {
            var copy = new ConnectorSetup();
            copy.Read(Write());
            return copy;
        }

        /// <summary>Returns the setup as text, for the block's storage and the network.</summary>
        /// <remarks>
        ///     A persisted format: line one is the format version; then <c>keep clear</c> where set; <c>manual</c> where not automatic; <c>offer except</c> or <c>request except</c>
        ///     where set, and one line per entry as <c>offer|request limit amount definition-id</c> or <c>... kind:Ingot</c> for a whole kind, the id last since a
        ///     subtype may hold spaces.
        /// </remarks>
        public string Write()
        {
            if (_unreadable != null)
                return _unreadable;
            var text = new StringBuilder();
            text.Append(FormatVersion).Append('\n');
            if (KeepsClear)
                text.Append(KeepClearLine).Append('\n');
            if (!IsAutomatic)
                text.Append(ManualLine).Append('\n');
            WriteList(text, OffersWord, Offers);
            WriteList(text, RequestsWord, Requests);
            return text.ToString();
        }

        /// <summary>Replaces this setup with the one <paramref name="text" /> holds, as <see cref="Write" /> wrote it.</summary>
        /// <remarks>
        ///     Lines it cannot read are skipped, so a damaged or newer setup loses only what it cannot understand. Whatever the
        ///     text says, the result keeps the rules the screen keeps: known limits and kinds only, amounts bounded as the screen
        ///     bounds them, no total in an all-except list, and no more than MostEntries entries a list.
        /// </remarks>
        public void Read(string text)
        {
            Clear();
            if (string.IsNullOrEmpty(text))
                return;
            var lines = text.Split('\n');
            // A higher version is a newer format, kept word for word to be written back unchanged rather than read as empty and
            // lost. A first line that is no version at all is damage: the lines are read as best they can be.
            int version;
            if (int.TryParse(lines[0].Trim().TrimStart('\uFEFF'), NumberStyles.None, CultureInfo.InvariantCulture, out version) && version > FormatVersion)
            {
                _unreadable = text;
                return;
            }
            for (var i = 0; i < lines.Length; i++)
            {
                // Only the line ending is cut: an item's id comes last on its line, and its subtype may end in spaces.
                var line = lines[i].TrimEnd('\r');
                if (line == KeepClearLine)
                    KeepsClear = true;
                else if (line == ManualLine)
                    IsAutomatic = false;
                else
                    ReadLine(line);
            }

            EndTotals(Offers);
            EndTotals(Requests);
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

        // A name exactly as Write writes it: Enum.TryParse would also take numbers and lists of names, which Write never does.
        static bool TryName<T>(string text, out T value) where T : struct
        {
            value = default(T);
            return Array.IndexOf(Enum.GetNames(typeof(T)), text) >= 0 && Enum.TryParse(text, out value);
        }

        // An item's id as its type and its subtype apart, split at the first '/': a type name holds none, a subtype may, and
        // the game's own id text writes an empty subtype as "(null)", which would not read back.
        static string IdText(MyDefinitionId what) => what.TypeId + "/" + (what.SubtypeName ?? "");

        static bool TryId(string text, out MyDefinitionId what)
        {
            what = default(MyDefinitionId);
            var slash = text.IndexOf('/');
            return slash > 0 && MyDefinitionId.TryParse(text.Substring(0, slash), text.Substring(slash + 1), out what);
        }

        /// <summary>Removes every entry, sets both lists to only these, and sets the switches as a new connector has them.</summary>
        public void Clear()
        {
            _unreadable = null;
            KeepsClear = false;
            IsAutomatic = true;
            Offers.IsAllExcept = false;
            Offers.Entries.Clear();
            Requests.IsAllExcept = false;
            Requests.Entries.Clear();
        }

        static void WriteList(StringBuilder text, string word, TransferList list)
        {
            if (list.IsAllExcept)
                text.Append(word).Append(' ').Append(AllExceptWord).Append('\n');
            foreach (var entry in list.Entries)
            {
                text.Append(word).Append(' ')
                    .Append(entry.Limit.ToString()).Append(' ')
                    .Append(entry.Amount.ToString("R", CultureInfo.InvariantCulture)).Append(' ')
                    .Append(entry.IsKind ? KindPrefix + entry.Kind.Value : IdText(entry.What)).Append('\n');
            }
        }

        void ReadLine(string line)
        {
            var parts = line.Split(new[] { ' ' }, 4);
            if (parts.Length < 2)
                return;
            var list = parts[0] == OffersWord ? Offers : parts[0] == RequestsWord ? Requests : null;
            if (list == null)
                return;
            if (parts.Length == 2)
            {
                if (parts[1] == AllExceptWord)
                    list.IsAllExcept = true;
                return;
            }

            EntryLimit limit;
            double amount;
            if (parts.Length < 4
                || !TryName(parts[1], out limit)
                || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out amount)
                || double.IsNaN(amount) || double.IsInfinity(amount) || amount < 0)
                return;
            var entry = new TransferEntry { Limit = limit, Amount = amount };
            if (parts[3].StartsWith(KindPrefix, StringComparison.Ordinal))
            {
                ItemKind kind;
                if (!TryName(parts[3].Substring(KindPrefix.Length), out kind))
                    return;
                entry.Kind = kind;
                entry.Limit = EntryLimit.None;
                entry.Amount = 0;
            }
            else if (!TryId(parts[3], out entry.What))
                return;
            else
                Bound(entry);

            // Kept as found, a single item beside its kind included: which kind an item is can hang on the mods loaded now,
            // and dropping it here would save it away for good. The rule that a kind replaces its single items is the screen's.
            if (list.Entries.Count < MostEntries && !list.Holds(entry))
                list.Entries.Add(entry);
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
