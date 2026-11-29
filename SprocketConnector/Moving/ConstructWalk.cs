using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace SprocketConnector.Moving
{
    /// <summary>One walk over a construct's blocks: its grids, sorters, connectors and inventories, as they were in one tick.</summary>
    public class ConstructWalk
    {
        readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        readonly List<IMyConveyorSorter> _sorters = new List<IMyConveyorSorter>();
        readonly List<IMyShipConnector> _connectors = new List<IMyShipConnector>();
        readonly List<IMyGasTank> _tanks = new List<IMyGasTank>();
        readonly List<KeyValuePair<Vector3D, IMyInventory>> _cargo = new List<KeyValuePair<Vector3D, IMyInventory>>();
        readonly List<KeyValuePair<Vector3D, IMyInventory>> _other = new List<KeyValuePair<Vector3D, IMyInventory>>();

        /// <summary>Walks the blocks of the construct <paramref name="grid" /> is on, as the game groups its grids now.</summary>
        public ConstructWalk(IMyCubeGrid grid)
        {
            MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, _grids);
            foreach (var each in _grids)
            {
                var cubeGrid = each as MyCubeGrid;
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
                    var tank = block as IMyGasTank;
                    if (tank != null)
                        _tanks.Add(tank);
                    var entity = (IMyEntity)block;
                    if (!entity.HasInventory)
                        continue;
                    var position = entity.GetPosition();
                    var tier = block is IMyCargoContainer ? _cargo : _other;
                    for (var i = 0; i < entity.InventoryCount; i++)
                    {
                        var inventory = entity.GetInventory(i);
                        if (inventory != null)
                            tier.Add(new KeyValuePair<Vector3D, IMyInventory>(position, inventory));
                    }
                }
            }
        }

        /// <summary>The construct's grids.</summary>
        public IReadOnlyList<IMyCubeGrid> Grids => _grids;

        /// <summary>The construct's conveyor sorters.</summary>
        public IReadOnlyList<IMyConveyorSorter> Sorters => _sorters;

        /// <summary>The construct's connectors.</summary>
        public IReadOnlyList<IMyShipConnector> Connectors => _connectors;

        /// <summary>The construct's gas tanks, of every gas.</summary>
        public IReadOnlyList<IMyGasTank> Tanks => _tanks;

        /// <summary>The inventories of the construct's cargo containers, each with its block's position.</summary>
        public IReadOnlyList<KeyValuePair<Vector3D, IMyInventory>> Cargo => _cargo;

        /// <summary>Every other inventory of the construct, each with its block's position.</summary>
        public IReadOnlyList<KeyValuePair<Vector3D, IMyInventory>> Other => _other;
    }
}
