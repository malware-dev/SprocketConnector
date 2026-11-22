using System;
using System.Collections.Generic;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces;
using VRage.Game;
using VRage.Game.ModAPI;
using IngameFilter = Sandbox.ModAPI.Ingame.MyInventoryItemFilter;

namespace SprocketConnector.Moving
{
    /// <summary>What a locked connector pair has learned about moving across it: which moves the game refused, and when that may have changed.</summary>
    /// <remarks>
    ///     A refusal is remembered rather than searched again, the game's conveyor check being a full search of the network.
    ///     Changes to either construct's grids forget them, at most once a second, so welding costs one listing a second.
    /// </remarks>
    public class PairCache
    {
        static readonly TimeSpan RefusalLifetime = TimeSpan.FromMinutes(1);
        static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);
        readonly Dictionary<Refusal, TimeSpan> _refusals = new Dictionary<Refusal, TimeSpan>();
        readonly List<IMyCubeGrid> _watched = new List<IMyCubeGrid>();
        readonly List<IMyGridGroupData> _groups = new List<IMyGridGroupData>();
        readonly List<IngameFilter> _filters = new List<IngameFilter>();
        readonly List<Refusal> _forgotten = new List<Refusal>();
        bool _isStale = true;
        bool _isChanging;
        TimeSpan _lastChange;
        int _changes;
        long _fingerprint;

        /// <summary>Notes that what reaches what may have changed: the refusals are forgotten and the grids listed again, at most once a second.</summary>
        public void Forget() => _isChanging = true;

        /// <summary>Returns how many times what reaches what has changed: a job planned under an older count lists its inventories again.</summary>
        public int ChangesAt(TimeSpan now)
        {
            if (_isChanging && now - _lastChange >= SettleTime)
            {
                _isChanging = false;
                _lastChange = now;
                _refusals.Clear();
                _isStale = true;
                _changes++;
            }

            return _changes;
        }

        /// <summary>Stops watching the grids while idle, keeping the refusals until they expire; the grids are watched again on next use.</summary>
        public void Release()
        {
            Unwatch();
            _isStale = true;
        }

        /// <summary>Stops watching the grids, as the pair undocks or a connector of it closes.</summary>
        public void Close()
        {
            Unwatch();
            _refusals.Clear();
            _isStale = true;
        }

        /// <summary>
        ///     Readies the cache for a job between <paramref name="a" /> and <paramref name="b" />, both just listed: forgets the
        ///     refusals where a sorter, trading setting or switch changed, and watches the grids as they are now.
        /// </summary>
        public void Ready(ConstructSide a, ConstructSide b)
        {
            var fingerprint = Fingerprint(a, b);
            if (fingerprint != _fingerprint)
            {
                _fingerprint = fingerprint;
                _refusals.Clear();
            }

            if (!_isStale)
                return;
            _isStale = false;
            Unwatch();
            Watch(a);
            Watch(b);
        }

        /// <summary>Returns true if moving <paramref name="what" /> from <paramref name="from" /> to <paramref name="to" /> was refused within the last minute.</summary>
        public bool IsRefused(IMyInventory from, IMyInventory to, MyDefinitionId what, TimeSpan now)
        {
            TimeSpan when;
            var key = new Refusal(from, to, what);
            if (!_refusals.TryGetValue(key, out when))
                return false;
            if (now - when < RefusalLifetime)
                return true;
            _refusals.Remove(key);
            return false;
        }

        /// <summary>Forgets every refusal now, as a job wakes from a rest that a refusal, kept a minute, would otherwise outlast.</summary>
        public void ForgetRefusals() => _refusals.Clear();

        /// <summary>Forgets the refusals of moves out of <paramref name="from" />, leaving the other direction's.</summary>
        public void ForgetRefusals(IReadOnlyList<IMyInventory> from)
        {
            _forgotten.Clear();
            foreach (var refusal in _refusals.Keys)
            {
                if (Contains(from, refusal.From))
                    _forgotten.Add(refusal);
            }

            foreach (var refusal in _forgotten)
                _refusals.Remove(refusal);
            _forgotten.Clear();
        }

        static bool Contains(IReadOnlyList<IMyInventory> inventories, IMyInventory inventory)
        {
            for (var i = 0; i < inventories.Count; i++)
            {
                if (inventories[i] == inventory)
                    return true;
            }

            return false;
        }

        /// <summary>Remembers that the game refused moving <paramref name="what" /> from <paramref name="from" /> to <paramref name="to" />.</summary>
        public void Refuse(IMyInventory from, IMyInventory to, MyDefinitionId what, TimeSpan now) => _refusals[new Refusal(from, to, what)] = now;

        // Blocks added or removed, ownership, grids splitting or merging or closing, and subgrids joining or leaving by
        // rotor, hinge or piston. Damage is left to the refusals' expiry: welding raises it every tick.
        void Watch(ConstructSide side)
        {
            foreach (var grid in side.Grids)
            {
                if (_watched.Contains(grid))
                    continue;
                _watched.Add(grid);
                grid.OnBlockAdded += BlockChanged;
                grid.OnBlockRemoved += BlockChanged;
                grid.OnBlockOwnershipChanged += GridChanged;
                grid.OnGridSplit += GridsChanged;
                grid.OnGridMerge += GridsChanged;
                grid.OnClose += Closed;
            }

            var group = MyAPIGateway.GridGroups.GetGridGroup(GridLinkTypeEnum.Mechanical, side.Connector.Block.CubeGrid);
            if (group == null || _groups.Contains(group))
                return;
            _groups.Add(group);
            group.OnGridAdded += GroupChanged;
            group.OnGridRemoved += GroupChanged;
            group.OnReleased += Released;
        }

        void Unwatch()
        {
            foreach (var grid in _watched)
            {
                grid.OnBlockAdded -= BlockChanged;
                grid.OnBlockRemoved -= BlockChanged;
                grid.OnBlockOwnershipChanged -= GridChanged;
                grid.OnGridSplit -= GridsChanged;
                grid.OnGridMerge -= GridsChanged;
                grid.OnClose -= Closed;
            }

            _watched.Clear();
            foreach (var group in _groups)
                Unwatch(group);
            _groups.Clear();
        }

        void Unwatch(IMyGridGroupData group)
        {
            group.OnGridAdded -= GroupChanged;
            group.OnGridRemoved -= GroupChanged;
            group.OnReleased -= Released;
        }

        void BlockChanged(IMySlimBlock block) => Forget();
        void GridChanged(IMyCubeGrid grid) => Forget();
        void GridsChanged(IMyCubeGrid one, IMyCubeGrid other) => Forget();
        void Closed(VRage.ModAPI.IMyEntity entity) => Forget();
        void GroupChanged(IMyGridGroupData group, IMyCubeGrid grid, IMyGridGroupData other) => Forget();

        // The game reuses a released group for other grids: it is let go at once.
        void Released(IMyGridGroupData group)
        {
            Unwatch(group);
            _groups.Remove(group);
            Forget();
        }

        // What raises no event but changes what reaches what: each sorter's switch, mode and filter, each connector's switch
        // and trading. The sorters' filters come in no fixed order, and the pair is asked either way round, so all is summed rather than chained.
        long Fingerprint(ConstructSide a, ConstructSide b) => Fingerprint(a) + Fingerprint(b);

        long Fingerprint(ConstructSide side)
        {
            long sum = 0;
            foreach (var sorter in side.Sorters)
            {
                long filters = 0;
                _filters.Clear();
                sorter.GetFilterList(_filters);
                foreach (var filter in _filters)
                    filters += Mix(filter.ItemId.GetHashCode(), filter.AllSubTypes ? 1 : 0);
                _filters.Clear();
                sum += Mix(sorter.EntityId, Mix(filters, (int)sorter.Mode * 4 + (sorter.DrainAll ? 2 : 0) + (sorter.Enabled ? 1 : 0)));
            }

            foreach (var connector in side.Connectors)
                sum += Mix(connector.EntityId, (connector.Enabled ? 2 : 0) + (IsTrading(connector) ? 1 : 0));
            return sum;
        }

        // One block's state mixed with its id, so the sum over blocks changes when any one does, and changes on two blocks
        // never cancel each other out.
        static long Mix(long id, long state)
        {
            unchecked
            {
                var mixed = (ulong)id * 0x9E3779B97F4A7C15UL ^ (ulong)state * 0xC2B2AE3D27D4EB4FUL;
                mixed ^= mixed >> 31;
                mixed *= 0x94D049BB133111EBUL;
                return (long)(mixed ^ (mixed >> 29));
            }
        }

        /// <summary>Returns true if <paramref name="connector" /> is in trade mode, which the game reads only as a terminal property.</summary>
        public static bool IsTrading(IMyShipConnector connector) => connector.GetProperty("Trading")?.AsBool()?.GetValue(connector) ?? false;

        struct Refusal : IEquatable<Refusal>
        {
            readonly IMyInventory _from;

            public IMyInventory From => _from;
            readonly IMyInventory _to;
            readonly MyDefinitionId _what;

            public Refusal(IMyInventory from, IMyInventory to, MyDefinitionId what)
            {
                _from = from;
                _to = to;
                _what = what;
            }

            public bool Equals(Refusal other) => _from == other._from && _to == other._to && _what == other._what;
            public override bool Equals(object other) => other is Refusal && Equals((Refusal)other);
            public override int GetHashCode() => (_from.GetHashCode() * 397 ^ _to.GetHashCode()) * 397 ^ _what.GetHashCode();
        }
    }
}
