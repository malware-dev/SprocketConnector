using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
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
        bool _hasCountedAll;

        /// <summary>Initializes the side of <paramref name="connector" />; its inventories are listed by <see cref="Refresh" />.</summary>
        public ConstructSide(ConnectorBlock connector)
        {
            Connector = connector;
        }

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

        /// <summary>Lists the construct's grids and inventories again, as they are now.</summary>
        public void Refresh()
        {
            _grids.Clear();
            _sorters.Clear();
            _connectors.Clear();
            _takeFrom.Clear();
            _putInto.Clear();
            ForgetCounts();
            MyAPIGateway.GridGroups.GetGroup(Connector.Block.CubeGrid, GridLinkTypeEnum.Mechanical, _grids);

            var origin = Connector.Block.GetPosition();
            var cargo = _cargo;
            var other = _other;
            cargo.Clear();
            other.Clear();
            foreach (var grid in _grids)
            {
                var cubeGrid = grid as MyCubeGrid;
                if (cubeGrid == null)
                    continue;
                foreach (var block in cubeGrid.GetFatBlocks())
                {
                    if (block.MarkedForClose)
                        continue;
                    var sorter = block as IMyConveyorSorter;
                    if (sorter != null)
                        _sorters.Add(sorter);
                    var connector = block as IMyShipConnector;
                    if (connector != null)
                        _connectors.Add(connector);
                    var entity = (IMyEntity)block;
                    if (!entity.HasInventory)
                        continue;
                    var distance = Vector3D.DistanceSquared(origin, entity.GetPosition());
                    var tier = block is IMyCargoContainer ? cargo : other;
                    for (var i = 0; i < entity.InventoryCount; i++)
                    {
                        var inventory = entity.GetInventory(i);
                        if (inventory != null)
                            tier.Add(new KeyValuePair<double, IMyInventory>(distance, inventory));
                    }
                }
            }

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
            if (_counts.TryGetValue(what, out count))
                return count;
            // Counted all at once, and not among them: none held.
            if (_hasCountedAll)
                return 0;
            // The same stacks added in the same order as CountAll adds them, so a plan and a step get the same number.
            count = 0;
            foreach (var inventory in _takeFrom)
            {
                if (IsGone(inventory))
                    continue;
                for (var i = 0; i < inventory.ItemCount; i++)
                {
                    var item = inventory.GetItemAt(i);
                    if (item.HasValue && (MyDefinitionId)item.Value.Type == what)
                        count += (double)item.Value.Amount;
                }
            }

            _counts[what] = count;
            return count;
        }

        /// <summary>The types the construct held at the last <see cref="CountAll" />.</summary>
        public IReadOnlyList<MyDefinitionId> HeldTypes => _held;

        /// <summary>Counts every type the construct holds in one pass over its inventories, rather than a pass a type, as a plan needs them all.</summary>
        public void CountAll()
        {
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
        }

        /// <summary>Forgets the counts, so they are made again from the inventories: each tick, and after a move.</summary>
        public void ForgetCounts()
        {
            _counts.Clear();
            _hasCountedAll = false;
        }
    }
}
