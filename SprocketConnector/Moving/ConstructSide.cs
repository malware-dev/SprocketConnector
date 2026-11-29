using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace SprocketConnector.Moving
{
    /// <summary>One construct's inventories as a connector sees them: in tiers, for taking from and putting into.</summary>
    /// <remarks>
    ///     A construct is the grids joined by rotors, hinges, pistons and wheels, never by connectors. Cargo containers come
    ///     first, then every other inventory, nearest the connector first within a tier. Nothing is put into a connector.
    /// </remarks>
    public class ConstructSide
    {

        readonly List<IMyInventory> _takeFrom = new List<IMyInventory>();
        readonly List<IMyInventory> _putInto = new List<IMyInventory>();
        readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        readonly List<IMyConveyorSorter> _sorters = new List<IMyConveyorSorter>();
        readonly List<IMyShipConnector> _connectors = new List<IMyShipConnector>();
        readonly List<KeyValuePair<double, IMyInventory>> _cargo = new List<KeyValuePair<double, IMyInventory>>();
        readonly List<KeyValuePair<double, IMyInventory>> _other = new List<KeyValuePair<double, IMyInventory>>();
        readonly Dictionary<MyDefinitionId, double> _counts = new Dictionary<MyDefinitionId, double>();
        readonly List<MyDefinitionId> _held = new List<MyDefinitionId>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<MyDefinitionId> _gases = new List<MyDefinitionId>();
        readonly WorkCounts _work;
        readonly ConstructWalks _walks;
        bool _hasCountedAll;
        int _countedAt;

        /// <summary>
        ///     Initializes the side of <paramref name="connector" />, listed from <paramref name="walks" /> and noting its listings
        ///     and counts in <paramref name="counts" />; its inventories are listed by <see cref="Refresh" />, and its gas tanks
        ///     too where <paramref name="listsTanks" />.
        /// </summary>
        /// <remarks>Listing the tanks costs a search of the conveyor network for each tank, so a side moving no gas lists none.</remarks>
        public ConstructSide(ConnectorBlock connector, ConstructWalks walks, WorkCounts counts, bool listsTanks)
        {
            Connector = connector;
            _walks = walks;
            _work = counts;
            _listsTanks = listsTanks;
        }

        readonly bool _listsTanks;

        /// <summary>The connector this side is seen from.</summary>
        public ConnectorBlock Connector { get; }

        /// <summary>The grids of the construct, as of the last <see cref="Refresh" />.</summary>
        public IReadOnlyList<IMyCubeGrid> Grids => _grids;

        /// <summary>Every inventory of the construct, in the order items are taken from them.</summary>
        public IReadOnlyList<IMyInventory> TakeFrom => _takeFrom;

        /// <summary>Every inventory of the construct that may receive items, connectors left out, in the order they are tried.</summary>
        public IReadOnlyList<IMyInventory> PutInto => _putInto;

        /// <summary>The construct's conveyor sorters, whose settings raise no event when they change.</summary>
        public IReadOnlyList<IMyConveyorSorter> Sorters => _sorters;

        /// <summary>The construct's connectors, whose trading setting raises no event when it changes.</summary>
        public IReadOnlyList<IMyShipConnector> Connectors => _connectors;

        /// <summary>The construct's gas tanks on the connector's conveyor network, of every gas, as of the last <see cref="Refresh" />.</summary>
        public IReadOnlyList<IMyGasTank> Tanks => _tanks;

        /// <summary>Lists the construct's grids and inventories again, as they are now.</summary>
        public void Refresh()
        {
            _work.Listings++;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            _grids.Clear();
            _sorters.Clear();
            _connectors.Clear();
            _takeFrom.Clear();
            _putInto.Clear();
            _tanks.Clear();
            ForgetCounts();
            var walk = _walks.Of(Connector.Block.CubeGrid);
            _grids.AddRange(walk.Grids);
            _sorters.AddRange(walk.Sorters);
            _connectors.AddRange(walk.Connectors);

            var origin = Connector.Block.GetPosition();
            var cargo = _cargo;
            var other = _other;
            cargo.Clear();
            other.Clear();
            foreach (var found in walk.Cargo)
                cargo.Add(new KeyValuePair<double, IMyInventory>(Vector3D.DistanceSquared(origin, found.Key), found.Value));
            foreach (var found in walk.Other)
                other.Add(new KeyValuePair<double, IMyInventory>(Vector3D.DistanceSquared(origin, found.Key), found.Value));

            cargo.Sort((a, b) => a.Key.CompareTo(b.Key));
            other.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var entry in cargo)
            {
                _takeFrom.Add(entry.Value);
                _putInto.Add(entry.Value);
            }

            foreach (var entry in other)
            {
                _takeFrom.Add(entry.Value);
                if (Receives(entry.Value))
                    _putInto.Add(entry.Value);
            }

            if (_listsTanks)
                ListTanks(walk);
            _work.ListingTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }

        // Gas reaches a tank only by conveyor (Mal, 2026-11-27: "It doesn't teleport."), and a mod cannot ask the game's gas
        // network, so a tank counts where its own inventory has a conveyor path to the connector's either way round, as the game
        // counts a gas path. One search of the network a tank, as the construct is listed.
        void ListTanks(ConstructWalk walk)
        {
            var at = Connector.Block.GetInventory(0);
            if (at == null)
                return;
            foreach (var tank in walk.Tanks)
            {
                var inventory = tank.GetInventory(0);
                if (inventory != null && TankUse.GasOf(tank) != null && (inventory.IsConnectedTo(at) || at.IsConnectedTo(inventory)))
                    _tanks.Add(tank);
            }
        }

        /// <summary>Returns the litres of <paramref name="gas" /> the construct's joined tanks able to take it hold now, stockpiling ones included.</summary>
        public double GasHeld(MyDefinitionId gas)
        {
            var held = 0.0;
            foreach (var tank in _tanks)
            {
                if (TankUse.GasOf(tank) == gas && TankUse.Takes(tank, gas))
                    held += TankUse.Held(tank);
            }

            return held;
        }

        /// <summary>Returns the litres of <paramref name="gas" /> the construct's joined tanks able to take it hold when full.</summary>
        public double GasCapacity(MyDefinitionId gas)
        {
            var capacity = 0.0;
            foreach (var tank in _tanks)
            {
                if (TankUse.GasOf(tank) == gas && TankUse.Takes(tank, gas))
                    capacity += tank.Capacity;
            }

            return capacity;
        }

        /// <summary>The gases the construct's joined tanks able to give hold any of now.</summary>
        public IReadOnlyList<MyDefinitionId> GasesHeld()
        {
            _gases.Clear();
            foreach (var tank in _tanks)
            {
                var gas = TankUse.GasOf(tank);
                if (gas != null && !_gases.Contains(gas.Value) && TankUse.Gives(tank, gas.Value) && TankUse.Held(tank) > 0)
                    _gases.Add(gas.Value);
            }

            return _gases;
        }

        /// <summary>Returns true if the block holding <paramref name="inventory" /> is closing or closed, as when ground down.</summary>
        public static bool IsGone(IMyInventory inventory)
        {
            var owner = inventory.Owner;
            return owner == null || owner.MarkedForClose || owner.Closed;
        }

        // Never a connector, and never a production block's output, which the game fills only from the block's own work.
        static bool Receives(IMyInventory inventory)
        {
            if (inventory.Owner is IMyShipConnector)
                return false;
            var production = inventory.Owner as IMyProductionBlock;
            return production == null || production.OutputInventory != inventory;
        }

        /// <summary>Returns how much of <paramref name="what" /> the construct holds, counted once until the counts are forgotten.</summary>
        /// <remarks>Over every inventory of the construct, as a stock level is about what the construct holds, reachable or not.</remarks>
        public double Count(MyDefinitionId what)
        {
            double count;
            if (IsCountOld())
                ForgetCounts();
            if (_counts.TryGetValue(what, out count))
                return count;
            // Counted all at once, and not among them: none held. Otherwise every type is counted in one pass, the one way of
            // counting, so a plan and a step get the same number.
            if (!_hasCountedAll)
            {
                CountAll();
                if (_counts.TryGetValue(what, out count))
                    return count;
            }

            return 0;
        }

        /// <summary>The types the construct held at the last <see cref="CountAll" />.</summary>
        public IReadOnlyList<MyDefinitionId> HeldTypes => _held;

        /// <summary>Counts every type the construct holds in one pass over its inventories, rather than a pass a type, as a plan needs them all.</summary>
        public void CountAll()
        {
            _work.CountPasses++;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            _counts.Clear();
            foreach (var inventory in _takeFrom)
            {
                if (IsGone(inventory))
                    continue;
                for (var i = 0; i < inventory.ItemCount; i++)
                {
                    var item = inventory.GetItemAt(i);
                    if (!item.HasValue)
                        continue;
                    MyDefinitionId what = item.Value.Type;
                    double count;
                    _counts.TryGetValue(what, out count);
                    _counts[what] = count + (double)item.Value.Amount;
                }
            }

            _held.Clear();
            _held.AddRange(_counts.Keys);
            _hasCountedAll = true;
            _countedAt = MyAPIGateway.Session.GameplayFrameCounter;
            _work.CountTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started;
        }

        /// <summary>Counts every type, where the counts were forgotten since.</summary>
        public void CountIfNeeded()
        {
            if (!_hasCountedAll || IsCountOld())
                CountAll();
        }

        /// <summary>Changes the count of <paramref name="what" /> by <paramref name="change" />, where the counts are made, as a transfer the mod made changed it.</summary>
        public void Moved(MyDefinitionId what, double change)
        {
            if (!_hasCountedAll)
                return;
            double count;
            if (!_counts.TryGetValue(what, out count))
                _held.Add(what);
            _counts[what] = System.Math.Max(0, count + change);
        }

        // Counts last a second, as a count is a pass over every inventory of the construct, which at a large base costs about a
        // millisecond (performance game test, 2026-11-26). Meanwhile a transfer the mod makes changes them by what moved, and
        // each transfer reads the live stack it takes from; what others move is seen within the second.
        bool IsCountOld() => _hasCountedAll && MyAPIGateway.Session.GameplayFrameCounter - _countedAt >= 60;

        /// <summary>Forgets the counts, so they are made again from the inventories as the construct next counts.</summary>
        public void ForgetCounts()
        {
            _counts.Clear();
            _hasCountedAll = false;
        }
    }
}
