using System;
using SprocketConnector.Setup;
using VRage.Game;

namespace SprocketConnector.Moving
{
    /// <summary>How much of an item one connector's lists let move to another's, from what each construct holds.</summary>
    /// <remarks>
    ///     Items only: gases are set on their tanks, outside these rules, in stage 5. Totals move nothing until stage 4 counts
    ///     them down, so no move ever sends one twice. Each item's kind is passed in, worked out once by the caller from the
    ///     game's definitions.
    /// </remarks>
    public static class TransferRules
    {
        /// <summary>No limit: what a request with no stock level wants.</summary>
        public const double NoLimit = double.PositiveInfinity;

        /// <summary>
        ///     Returns how much of <paramref name="what" />, of <paramref name="kind" />, a connector whose offer list is
        ///     <paramref name="offers" /> gives, its construct holding <paramref name="held" />.
        /// </summary>
        public static double Offered(TransferList offers, MyDefinitionId what, ItemKind kind, double held)
        {
            if (kind == ItemKind.Gas || held <= 0)
                return 0;
            var entry = EntryFor(offers, what, kind);
            if (entry == null)
                return offers.IsAllExcept ? held : 0;
            // A whole kind moves all or nothing: all of it in only-these, none of it in all-except.
            if (entry.IsKind)
                return offers.IsAllExcept ? 0 : held;
            switch (entry.Limit)
            {
                case EntryLimit.None:
                    // Only-these: all of it. All-except: none of it.
                    return offers.IsAllExcept ? 0 : held;
                case EntryLimit.Stock:
                    // Hold back: everything above the amount.
                    return Math.Max(0, held - entry.Amount);
                default:
                    return 0;
            }
        }

        /// <summary>
        ///     Returns how much of <paramref name="what" />, of <paramref name="kind" />, a connector whose request list is
        ///     <paramref name="requests" /> takes, its construct holding <paramref name="held" />; <see cref="NoLimit" /> for
        ///     as much as fits.
        /// </summary>
        public static double Wanted(TransferList requests, MyDefinitionId what, ItemKind kind, double held)
        {
            if (kind == ItemKind.Gas)
                return 0;
            var entry = EntryFor(requests, what, kind);
            if (entry == null)
                return requests.IsAllExcept ? NoLimit : 0;
            if (entry.IsKind)
                return requests.IsAllExcept ? 0 : NoLimit;
            switch (entry.Limit)
            {
                case EntryLimit.None:
                    // Only-these: as much as fits. All-except: none of it.
                    return requests.IsAllExcept ? 0 : NoLimit;
                case EntryLimit.Stock:
                    // A stock level: what is short of it.
                    return Math.Max(0, entry.Amount - held);
                default:
                    return 0;
            }
        }

        /// <summary>
        ///     Returns how much of <paramref name="what" />, of <paramref name="kind" />, moves from a connector setup
        ///     <paramref name="from" />, its construct holding <paramref name="heldFrom" />, to one set up as
        ///     <paramref name="to" />, its construct holding <paramref name="heldTo" />, before what fits is known.
        /// </summary>
        /// <remarks>A counted item moves in whole units; nothing moves from or to a setup this version cannot read.</remarks>
        public static double Amount(ConnectorSetup from, ConnectorSetup to, MyDefinitionId what, ItemKind kind, double heldFrom, double heldTo)
        {
            if (from.IsUnreadable || to.IsUnreadable)
                return 0;
            var amount = Math.Min(Offered(from.Offers, what, kind, heldFrom), Wanted(to.Requests, what, kind, heldTo));
            if (ItemKinds.IsCounted(kind))
                amount = Math.Floor(amount);
            return amount > 0 ? amount : 0;
        }

        /// <summary>
        ///     Returns true if <paramref name="what" /> could go back and forth between connectors set up as <paramref name="a" />
        ///     and <paramref name="b" />: they contradict each other, and it moves in neither direction.
        /// </summary>
        /// <remarks>
        ///     Judged from the lists alone, never from what is held, so a later count never lets the type go back. It goes back
        ///     and forth only where each list lets it go to the other, and each side has a stock at which it both gives and
        ///     wants it; a side that gives only above the stock it wants below settles there.
        /// </remarks>
        public static bool MovesBothWays(ConnectorSetup a, ConnectorSetup b, MyDefinitionId what, ItemKind kind) =>
            Allows(a, b, what, kind) && Allows(b, a, what, kind) && GivesAndWants(a, what, kind) && GivesAndWants(b, what, kind);

        // Whether the lists ever let what go from one to the other: offered from as much as can be held, wanted from none.
        static bool Allows(ConnectorSetup from, ConnectorSetup to, MyDefinitionId what, ItemKind kind) =>
            Amount(from, to, what, kind, double.MaxValue, 0) > 0;

        // Whether some stock exists at which the setup both offers what and requests it: it offers above a hold back (none
        // for All) and requests below a stock level (none for All).
        static bool GivesAndWants(ConnectorSetup setup, MyDefinitionId what, ItemKind kind) =>
            GivesAbove(setup.Offers, what, kind) < WantsBelow(setup.Requests, what, kind);

        static double GivesAbove(TransferList offers, MyDefinitionId what, ItemKind kind)
        {
            if (Offered(offers, what, kind, double.MaxValue) <= 0)
                return double.PositiveInfinity;
            var entry = EntryFor(offers, what, kind);
            return entry != null && !entry.IsKind && entry.Limit == EntryLimit.Stock ? entry.Amount : 0;
        }

        static double WantsBelow(TransferList requests, MyDefinitionId what, ItemKind kind)
        {
            if (Wanted(requests, what, kind, 0) <= 0)
                return 0;
            var entry = EntryFor(requests, what, kind);
            return entry != null && !entry.IsKind && entry.Limit == EntryLimit.Stock ? entry.Amount : double.PositiveInfinity;
        }

        // An item's own entry wins over its kind's, where a setup read from storage holds both.
        static TransferEntry EntryFor(TransferList list, MyDefinitionId what, ItemKind kind) => list.Find(what) ?? list.Find(kind);
    }
}
