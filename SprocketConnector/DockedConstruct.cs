using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using MyShipConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector
{
    /// <summary>The construct docked to one connector, and its name.</summary>
    /// <remarks>
    ///     Read by players' scripts and by Sprocket, which may read it often: which grid is the largest is kept, and worked out
    ///     again only after the docked construct's grids or blocks change (Mal, 2026-11-29: "Performance is paramount"). The
    ///     name itself is read from that grid each time, as a rename raises nothing a mod sees.
    /// </remarks>
    public sealed class DockedConstruct
    {
        readonly IMyShipConnector _connector;
        readonly List<IMyCubeGrid> _grids = new List<IMyCubeGrid>();
        IMyCubeGrid _near;
        IMyGridGroupData _group;
        IMyCubeGrid _largest;
        bool _isStale;

        /// <summary>Initializes the docked construct of <paramref name="connector" />.</summary>
        public DockedConstruct(IMyShipConnector connector)
        {
            _connector = connector;
        }

        /// <summary>Returns the name of the largest grid of the construct locked to the connector, or empty where none is.</summary>
        /// <remarks>
        ///     The construct is the grids joined mechanically to the other connector's grid. Largest is by block count; a tie goes
        ///     to the other connector's own grid, then to the lowest entity id. Read on the game thread, as the game reads
        ///     terminal properties.
        /// </remarks>
        public string Name
        {
            get
            {
                var near = _connector.Status == MyShipConnectorStatus.Connected ? _connector.OtherConnector?.CubeGrid : null;
                if (near == null)
                {
                    Forget();
                    return "";
                }

                if (near != _near)
                    Watch(near);
                if (_isStale)
                    FindLargest();
                return _largest?.CustomName ?? "";
            }
        }

        /// <summary>Stops watching the docked construct, as the connector unlocks or closes.</summary>
        public void Forget()
        {
            if (_group != null)
            {
                _group.OnGridAdded -= GridAdded;
                _group.OnGridRemoved -= GridRemoved;
                _group.OnReleased -= Released;
                _group = null;
            }

            foreach (var grid in _grids)
                Unwatch(grid);
            _grids.Clear();
            _near = null;
            _largest = null;
            _isStale = false;
        }

        void Watch(IMyCubeGrid near)
        {
            Forget();
            _near = near;
            _group = near.GetGridGroup(GridLinkTypeEnum.Mechanical);
            if (_group != null)
            {
                _group.OnGridAdded += GridAdded;
                _group.OnGridRemoved += GridRemoved;
                _group.OnReleased += Released;
                _group.GetGrids(_grids);
            }

            if (!_grids.Contains(near))
                _grids.Add(near);
            foreach (var grid in _grids)
            {
                grid.OnBlockAdded += BlockChanged;
                grid.OnBlockRemoved += BlockChanged;
            }

            _isStale = true;
        }

        void Unwatch(IMyCubeGrid grid)
        {
            grid.OnBlockAdded -= BlockChanged;
            grid.OnBlockRemoved -= BlockChanged;
        }

        void FindLargest()
        {
            _isStale = false;
            _largest = _near;
            var most = BlockCount(_near);
            foreach (var grid in _grids)
            {
                var count = BlockCount(grid);
                if (count > most || (count == most && _largest != _near && grid.EntityId < _largest.EntityId))
                {
                    _largest = grid;
                    most = count;
                }
            }
        }

        void BlockChanged(IMySlimBlock block) => _isStale = true;

        void GridAdded(IMyGridGroupData group, IMyCubeGrid grid, IMyGridGroupData from)
        {
            if (_grids.Contains(grid))
                return;
            _grids.Add(grid);
            grid.OnBlockAdded += BlockChanged;
            grid.OnBlockRemoved += BlockChanged;
            _isStale = true;
        }

        // The other connector's own grid leaving is a regrouping around it: the next read watches its group afresh.
        void GridRemoved(IMyGridGroupData group, IMyCubeGrid grid, IMyGridGroupData to)
        {
            if (grid == _near)
            {
                Forget();
                return;
            }

            if (_grids.Remove(grid))
                Unwatch(grid);
            _isStale = true;
        }

        // The game pools groups: a group let go is never watched again.
        void Released(IMyGridGroupData group) => Forget();

        static int BlockCount(IMyCubeGrid grid) => (grid as MyCubeGrid)?.BlocksCount ?? 0;
    }
}
