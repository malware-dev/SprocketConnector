using System;
using SprocketConnector.Setup;
using VRage;
using VRage.Game;

namespace SprocketConnector.Moving
{
    /// <summary>How much of an item one connector's lists let move to another's, from what each construct holds.</summary>
    /// <remarks>
    ///     Items only: gases are set on their tanks, outside these rules, in stage 5. A total gives or takes up to its amount,
    ///     and is counted down by what each transfer moved (<see cref="CountDown" />), so no total is ever sent twice. Each
    ///     item's kind is passed in, worked out once by the caller from the game's definitions.
    /// </remarks>
    public static class TransferRules
    {
        /// <summary>No limit: what a request with no stock level wants.</summary>
        public const double NoLimit = double.PositiveInfinity;

        /// <summary>
        ///     Counts the total <paramref name="list" /> holds for <paramref name="what" /> down by <paramref name="moved" />,
        ///     removing it once used up; returns true if the list changed.
        /// </summary>
        /// <remarks>Only an item's own entry holds a total: a whole kind moves all or nothing.</remarks>
        public static bool CountDown(TransferList list, MyDefinitionId what, double moved)
        {
            var entry = list.Find(what);
            if (entry == null || entry.Limit != EntryLimit.Total || moved <= 0)
                return false;
            // To the six decimals the game moves ores and ingots in, so no remainder too small to move is left behind.
            entry.Amount = Math.Round(entry.Amount - moved, 6);
            // Below the least an ore or ingot moves it is used up; counted items count down in whole units.
            // Used up, it goes. Beside its whole kind, which only a saved setup holds, the kind then covers the item, as the
            // list says (decided 2026-11-24, for Mal to confirm).
            // So is a remainder the game's fixed-point numbers round to nothing: no transfer could ever move it.
            if (entry.Amount < ConnectorSetup.LeastAmount || (double)(MyFixedPoint)entry.Amount <= 0)
                list.Entries.Remove(entry);
            return true;
        }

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
                case EntryLimit.Total:
                    // Up to what is left of the total; an all-except list never holds one.
                    return offers.IsAllExcept ? 0 : Math.Min(held, Math.Max(0, entry.Amount));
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
                case EntryLimit.Total:
                    // Up to what is left of the total, whatever is held; an all-except list never holds one.
                    return requests.IsAllExcept ? 0 : Math.Max(0, entry.Amount);
                default:
                    return 0;
            }
        }

        /// <summary>
        ///     Returns how much of <paramref name="what" />, of <paramref name="kind" />, moves from a connector setup
        ///     <paramref name="from" />, its construct holding <paramref name="heldFrom" />, to one set up as
        ///     <paramref name="to" />, its construct holding <paramref name="heldTo" />, before what fits is known.
        /// </summary>
        /// <remarks>A counted item moves in whole units.</remarks>
        public static double Amount(ConnectorSetup from, ConnectorSetup to, MyDefinitionId what, ItemKind kind, double heldFrom, double heldTo)
        {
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

        /// <summary>Returns true if the lists ever let <paramref name="what" /> go from a connector set up as <paramref name="from" /> to one set up as <paramref name="to" />: offered from as much as can be held, wanted from none.</summary>
        public static bool Allows(ConnectorSetup from, ConnectorSetup to, MyDefinitionId what, ItemKind kind) =>
            Amount(from, to, what, kind, double.MaxValue, 0) > 0;

        /// <summary>
        ///     Returns true if a construct passes <paramref name="what" /> on, in by a connector set up as <paramref name="arriving" />
        ///     and out by one set up as <paramref name="leaving" />: some stock exists at which it both wants it in and gives it out.
        /// </summary>
        /// <remarks>One connector both ways is the stage 3 rule: a side that gives only above the stock it wants below settles there.</remarks>
        public static bool PassesOn(ConnectorSetup arriving, ConnectorSetup leaving, MyDefinitionId what, ItemKind kind) =>
            GivesAbove(leaving.Offers, what, kind) < WantsBelow(arriving.Requests, what, kind);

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
