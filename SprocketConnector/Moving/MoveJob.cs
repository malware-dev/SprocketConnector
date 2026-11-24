using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using SprocketConnector.Setup;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>One move on the server, from one docked construct to the other, a transfer at a time.</summary>
    /// <remarks>
    ///     It waits first until the game reports the two sides connected, as the game joins their conveyors only at a later
    ///     rebuild. Its plan is only the item types that may move; each transfer's amount is worked out again from live counts
    ///     just before it, so moves running at once, as a station serving two ships, never overshoot a hold back or a stock
    ///     level. A type both connectors' lists would move both ways moves in neither.
    /// </remarks>
    public class MoveJob : IJob
    {
        static readonly TimeSpan FirstWaitStep = TimeSpan.FromSeconds(1);
        static readonly TimeSpan LaterWaitStep = TimeSpan.FromSeconds(10);
        static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(10);
        static readonly TimeSpan BlockedRest = TimeSpan.FromSeconds(10);

        // Below this an ore's or ingot's amount is counting noise, as stock levels summed from six-decimal amounts leave.
        const double NoiseFloor = 0.01;

        readonly PairCache _cache;
        readonly Func<MyDefinitionId, ItemKind> _kindOf;
        readonly Action<ConnectorBlock, bool> _counted;
        readonly List<MyDefinitionId> _plan = new List<MyDefinitionId>();
        readonly TimeSpan _started;
        TimeSpan _nextCheck;
        bool _isConnected;
        bool _needsPlan = true;
        int _next;
        int _plannedUnder;
        int _blocked;
        bool _hasRested;
        TimeSpan _sleepsUntil;

        /// <summary>Initializes a move from <paramref name="from" />'s construct to <paramref name="to" />'s, learning across the pair in <paramref name="cache" />.</summary>
        /// <remarks><paramref name="counted" /> is told each connector whose totals a transfer counted down, and whether one was used up.</remarks>
        public MoveJob(ConnectorBlock from, ConnectorBlock to, bool isAutomatic, PairCache cache, Func<MyDefinitionId, ItemKind> kindOf, Action<ConnectorBlock, bool> counted,
            TimeSpan now)
        {
            From = new ConstructSide(from);
            To = new ConstructSide(to);
            IsAutomatic = isAutomatic;
            _cache = cache;
            _kindOf = kindOf;
            _counted = counted;
            _started = now;
            _nextCheck = now;
        }

        /// <summary>The side items leave.</summary>
        public ConstructSide From { get; }

        /// <summary>The side items reach.</summary>
        public ConstructSide To { get; }

        /// <summary>Whether the move was started by the connectors locking, rather than by a press.</summary>
        public bool IsAutomatic { get; private set; }

        /// <summary>Makes the move a pressed one, which the Automatic switch no longer ends, planned again from what is held now.</summary>
        public void Press()
        {
            IsAutomatic = false;
            _needsPlan = true;
        }

        /// <summary>Returns true once the move has nothing left to do.</summary>
        public bool IsDone { get; private set; }

        /// <summary>Has the plan made again, from the setups as they now are, before the next transfer.</summary>
        public void Replan()
        {
            _needsPlan = true;
            // A plan from changed lists gets its own rest, as the first one's refusals may still stand.
            _hasRested = false;
        }

        /// <summary>Ends the move.</summary>
        public void End() => IsDone = true;

        /// <inheritdoc />
        public void Fail() => End();

        /// <summary>Returns true if the move may go on: both connectors whole, still locked to each other, and set up by setups this version reads.</summary>
        public bool IsStillDocked()
        {
            var from = From.Connector.Block;
            var to = To.Connector.Block;
            return !from.MarkedForClose && !to.MarkedForClose
                && from.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected && from.OtherConnector == to
                && !From.Connector.Setup.IsUnreadable && !To.Connector.Setup.IsUnreadable
                && !PairCache.IsTrading(from) && !PairCache.IsTrading(to)
                // Joined into one construct meanwhile, as by a merge block: there is no other side left.
                && !MyAPIGateway.GridGroups.HasConnection(from.CubeGrid, to.CubeGrid, GridLinkTypeEnum.Mechanical);
        }

        /// <summary>Takes one step, which may cost one search of the conveyor network; returns true if it did.</summary>
        public bool Step(TimeSpan now)
        {
            if (!_isConnected)
                return Wait(now);
            // A rest holds against grid changes, as welding raises them every second; a press or setup change still ends it.
            if (!_needsPlan && now < _sleepsUntil)
                return false;
            // Grids changed under the plan: their inventories are listed again.
            if (_needsPlan || _cache.ChangesAt(now) != _plannedUnder)
            {
                // A walk over both constructs: it counts against the tick's budget, so many jobs never plan in one tick.
                Plan(now);
                return true;
            }

            if (_plan.Count == 0)
            {
                IsDone = true;
                return false;
            }

            // Waking from a rest: what is held may have changed, so the plan is made again first, and what was refused is tried
            // again, or a refusal kept a minute would outlast the rest.
            if (_sleepsUntil != TimeSpan.Zero)
            {
                _cache.ForgetRefusals(From.TakeFrom);
                // A walk over both constructs: it counts against the tick's budget, so many jobs never plan in one tick.
                Plan(now);
                return true;
            }

            if (_next >= _plan.Count)
                _next = 0;
            var what = _plan[_next];
            // As the game holds it: an amount its fixed-point numbers round to nothing cannot move at all.
            var amount = (double)(MyFixedPoint)Amount(what);
            // A weighed amount below a hundredth is counting noise, not worth a conveyor search; but a total's last crumb moves
            // down to the least the game moves, or it would be left for good.
            if (amount < (IsCrumbOfTotal(what) ? ConnectorSetup.LeastAmount : NoiseFloor) || amount <= 0)
            {
                _plan.RemoveAt(_next);
                _blocked = 0;
                return false;
            }

            if (!MoveSome(what, amount, now))
            {
                // Nowhere it can go now, full or refused: the other types first. Once none can go, an automatic move is done,
                // as it tops up on docking only; a pressed one rests before trying again, as room is made or a refusal expires.
                _next++;
                if (++_blocked >= _plan.Count)
                {
                    _blocked = 0;
                    // An automatic move rests once, as a refusal just after the conveyors join may pass.
                    if (IsAutomatic && _hasRested)
                        IsDone = true;
                    else
                    {
                        _hasRested = true;
                        _sleepsUntil = now + BlockedRest;
                    }
                }

                return false;
            }

            _blocked = 0;
            _next++;
            return true;
        }

        // Asks the game whether the two connectors are joined yet: once a second at first, then every ten seconds, for as long
        // as they stay locked, so a pair whose conveyors never join, as when one side trades, costs little.
        bool Wait(TimeSpan now)
        {
            if (now < _nextCheck)
                return false;
            _nextCheck = now + (now - _started < FirstWait ? FirstWaitStep : LaterWaitStep);
            var from = From.Connector.Block.GetInventory(0);
            var to = To.Connector.Block.GetInventory(0);
            _isConnected = from != null && to != null && from.IsConnectedTo(to);
            return true;
        }

        // The item types that may move: every type the giving side holds whose amount is above nothing, and which the two
        // lists would not move both ways. A list's kinds and all-except mode name no types themselves, so the types come
        // from what is held.
        void Plan(TimeSpan now)
        {
            _needsPlan = false;
            _plannedUnder = _cache.ChangesAt(now);
            _blocked = 0;
            _sleepsUntil = TimeSpan.Zero;
            _plan.Clear();
            _next = 0;
            From.Refresh();
            To.Refresh();
            _cache.Ready(From, To);
            // One pass over each construct's inventories counts every type, rather than a pass a type.
            From.CountAll();
            To.CountAll();
            foreach (var what in From.HeldTypes)
            {
                var kind = _kindOf(what);
                if (TransferRules.Amount(From.Connector.Setup, To.Connector.Setup, what, kind, From.Count(what), To.Count(what)) > 0
                    && !TransferRules.MovesBothWays(From.Connector.Setup, To.Connector.Setup, what, kind))
                    _plan.Add(what);
            }
        }

        // Whether a total on either side has only a crumb left of what: below the noise floor, so its last remainder moves.
        bool IsCrumbOfTotal(MyDefinitionId what) => IsCrumb(From.Connector.Setup.Offers.Find(what)) || IsCrumb(To.Connector.Setup.Requests.Find(what));

        static bool IsCrumb(TransferEntry entry) => entry != null && entry.Limit == EntryLimit.Total && entry.Amount < NoiseFloor;

        double Amount(MyDefinitionId what) =>
            TransferRules.Amount(From.Connector.Setup, To.Connector.Setup, what, _kindOf(what), From.Count(what), To.Count(what));

        // One transfer of what, at most amount: from the first inventory holding it, by the tiers, to the first that takes it
        // and was not refused lately. A transfer that moves nothing where the destination has room is the game's conveyor
        // check refusing, and is remembered. Returns false if no pair of inventories is left to try.
        bool MoveSome(MyDefinitionId what, double amount, TimeSpan now)
        {
            // The least worth looking for room for and taking from: a hundredth, or a total's last crumb, so a nearly full target
            // is never taken for a refusing one.
            var unit = (MyFixedPoint)(ItemKinds.IsCounted(_kindOf(what)) ? 1 : IsCrumbOfTotal(what) ? ConnectorSetup.LeastAmount : NoiseFloor);
            foreach (var source in From.TakeFrom)
            {
                // A block ground down since the last listing is passed over: its inventory goes with it.
                if (ConstructSide.IsGone(source))
                    continue;
                var index = IndexOf(source, what, unit);
                if (index < 0)
                    continue;
                foreach (var target in To.PutInto)
                {
                    if (target == source || ConstructSide.IsGone(target) || _cache.IsRefused(source, target, what, now) || !target.CanItemsBeAdded(unit, what))
                        continue;
                    var stack = (double)source.GetItemAt(index).Value.Amount;
                    var before = (double)source.GetItemAmount(what);
                    var tried = (MyFixedPoint)Math.Min(amount, stack);
                    // Less than the game can move, through rounding: nothing to try, and no refusal to learn.
                    if ((double)tried <= 0)
                        continue;
                    source.TransferItemTo(target, index, amount: tried, checkConnection: true);
                    var moved = before - (double)source.GetItemAmount(what);
                    From.ForgetCounts();
                    To.ForgetCounts();
                    // Totals count down by exactly what moved, on both sides, so none is ever sent twice.
                    // One used up goes from its list, which changes what the lists allow: told as such, so every job on the
                    // connector plans again.
                    if (TransferRules.CountDown(From.Connector.Setup.Offers, what, moved))
                        _counted(From.Connector, From.Connector.Setup.Offers.Find(what) == null);
                    if (TransferRules.CountDown(To.Connector.Setup.Requests, what, moved))
                        _counted(To.Connector, To.Connector.Setup.Requests.Find(what) == null);
                    // The game moves what part fits, and the target had room for a unit: nothing moved is the conveyor check refusing.
                    if (moved <= 0)
                        _cache.Refuse(source, target, what, now);
                    return true;
                }
            }

            return false;
        }

        // The first stack of what holding at least a unit: a dust-sized remainder would move nothing, and read as a refusal.
        static int IndexOf(IMyInventory inventory, MyDefinitionId what, MyFixedPoint unit)
        {
            for (var i = 0; i < inventory.ItemCount; i++)
            {
                var item = inventory.GetItemAt(i);
                if (item.HasValue && (MyDefinitionId)item.Value.Type == what && item.Value.Amount >= unit)
                    return i;
            }

            return -1;
        }

        /// <summary>Forgets this tick's counts, so the next transfer sees what others moved meanwhile.</summary>
        public void ForgetCounts()
        {
            From.ForgetCounts();
            To.ForgetCounts();
        }
    }
}
