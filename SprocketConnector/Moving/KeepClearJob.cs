using System;
using SprocketConnector.Setup;
using VRage;
using VRage.Game;

namespace SprocketConnector.Moving
{
    /// <summary>Moves whatever is in a connector set to keep clear on into its own construct, a transfer at a time.</summary>
    /// <remarks>
    ///     By the tiers, never into a connector. It stands back while the connector has Collect all on, which pulls items in
    ///     from the conveyors itself, so the two would pass them back and forth; Throw out on while unlocked, which empties it
    ///     itself (a locked connector throws nothing); or trading on, as goods put there to sell stay.
    /// </remarks>
    public class KeepClearJob : IJob
    {
        static readonly TimeSpan BlockedRest = TimeSpan.FromSeconds(10);
        readonly PairCache _cache = new PairCache();
        readonly Func<MyDefinitionId, ItemKind> _kindOf;
        readonly Action<IJob> _due;
        readonly WorkCounts _work;
        bool _isReady;
        int _listedUnder;
        TimeSpan _sleepsUntil;
        TimeSpan _waitsUntil;    // as the world loads, until its conveyors are joined

        /// <summary>Initializes the job for <paramref name="connector" />, telling <paramref name="due" /> each time it has work sooner than it last said, listing from <paramref name="walks" /> and noting its costly steps in <paramref name="counts" />.</summary>
        public KeepClearJob(ConnectorBlock connector, Func<MyDefinitionId, ItemKind> kindOf, Action<IJob> due, ConstructWalks walks, WorkCounts counts)
        {
            Side = new ConstructSide(connector, walks, counts, false);
            _work = counts;
            _kindOf = kindOf;
            _due = due;
        }

        /// <summary>The connector's construct.</summary>
        public ConstructSide Side { get; }

        /// <summary>Returns true while the job has nothing to do, until woken.</summary>
        public bool IsDone { get; private set; }

        /// <inheritdoc />
        public TimeSpan DueAt => IsDone ? TimeSpan.MaxValue : _sleepsUntil > _waitsUntil ? _sleepsUntil : _waitsUntil;

        /// <summary>Returns true if a step failed, until the connector's setup changes.</summary>
        public bool HasFailed { get; private set; }

        /// <summary>Has the job go on, as items landed in the connector; where <paramref name="isChanged" />, as after a setup change, its inventories are listed again and its refusals and rest dropped.</summary>
        public void Wake(bool isChanged)
        {
            IsDone = false;
            // Items landing do not cut a rest short: what could not go a moment ago still cannot.
            if (isChanged)
            {
                HasFailed = false;
                _isReady = false;
                EndRest(true);
            }

            _due(this);
        }

        /// <summary>Ends a rest now; where <paramref name="forgetsRefusals" />, also the refusals it was waiting out.</summary>
        /// <remarks>A job that is done stays out of the round: the runner puts it back.</remarks>
        public void EndRest(bool forgetsRefusals)
        {
            _sleepsUntil = TimeSpan.Zero;
            if (forgetsRefusals)
                _cache.ForgetRefusals();
        }

        /// <summary>Has the job do nothing before <paramref name="until" />, whatever wakes it.</summary>
        public void WaitUntil(TimeSpan until) => _waitsUntil = until;

        /// <summary>Forgets every refusal, as who may take from whom changed.</summary>
        public void Forget() => _cache.Forget();

        /// <summary>Stops watching the construct.</summary>
        public void Close() => _cache.Close();

        /// <summary>Stops watching the construct's grids until the job is next used.</summary>
        public void Release()
        {
            _isReady = false;
            _cache.Release();
        }

        /// <inheritdoc />
        /// <remarks>It stays idle until the connector's setup changes.</remarks>
        public void Fail(TimeSpan now)
        {
            HasFailed = true;
            IsDone = true;
            _isReady = false;
            _cache.Release();
        }

        /// <summary>Takes one step, which may cost one search of the conveyor network; returns true if it did.</summary>
        public bool Step(TimeSpan now)
        {
            if (now < _sleepsUntil || now < _waitsUntil)
                return false;
            // Waking from a rest: what was refused is tried again, as a refusal kept a minute would outlast the rest.
            if (_sleepsUntil != TimeSpan.Zero)
                EndRest(true);

            var connector = Side.Connector;
            var inventory = connector.Block.GetInventory(0);
            if (connector.Block.MarkedForClose || !connector.KeepsClear || inventory == null || inventory.ItemCount == 0)
            {
                // Idle, still watching the grids, so a wake lists nothing again unless they changed; switched off, it lets them go.
                IsDone = true;
                if (!connector.KeepsClear)
                {
                    _isReady = false;
                    _cache.Release();
                }

                return false;
            }

            // Collect all pulls items in itself, Throw out throws them out while unlocked, and a trading connector holds goods put
            // there to sell: each wins over Keep clear. Turning one off raises nothing: a rest, then a look again.
            var throwsOut = connector.Block.ThrowOut && connector.Block.Status != Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected;
            if (connector.Block.CollectAll || throwsOut || PairCache.IsTrading(connector.Block))
            {
                _sleepsUntil = now + BlockedRest;
                return false;
            }

            // Listed again only after a setup change or an event on the grids, never for each item landing.
            if (!_isReady || _cache.ChangesAt(now) != _listedUnder)
            {
                _isReady = true;
                _listedUnder = _cache.ChangesAt(now);
                Side.Refresh();
                _cache.Ready(Side, Side);
                // A walk over the construct: it counts against the tick's budget.
                return true;
            }

            for (var index = 0; index < inventory.ItemCount; index++)
            {
                var item = inventory.GetItemAt(index);
                if (!item.HasValue)
                    continue;
                MyDefinitionId what = item.Value.Type;
                var unit = (MyFixedPoint)(ItemKinds.IsCounted(_kindOf(what)) ? 1 : 0.01);
                foreach (var target in Side.PutInto)
                {
                    if (ConstructSide.IsGone(target) || !ConveyorUse.IsOn(target) || _cache.IsRefused(inventory, target, what, now) || !target.CanItemsBeAdded(unit, what))
                        continue;
                    var before = (double)inventory.GetItemAmount(what);
                    _work.Transfers++;
                    inventory.TransferItemTo(target, index, checkConnection: true);
                    // The game moves what part fits, and the target had room for a unit: nothing moved is the conveyor check refusing.
                    if (before - (double)inventory.GetItemAmount(what) <= 0)
                        _cache.Refuse(inventory, target, what, now);
                    return true;
                }
            }

            // Nothing in it can go anywhere now: a rest before trying again, as room is made or a refusal expires.
            _sleepsUntil = now + BlockedRest;
            return false;
        }
    }
}
