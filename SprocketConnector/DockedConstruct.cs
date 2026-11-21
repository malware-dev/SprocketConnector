using System.Collections.Generic;
using Sandbox.Game.Entities;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using MyShipConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector
{
    /// <summary>The name of the construct docked to a connector.</summary>
    public static class DockedConstruct
    {
        /// <summary>Returns the name of the largest grid of the construct locked to <paramref name="connector" />, or empty where none is.</summary>
        /// <remarks>
        ///     The construct is the grids joined mechanically to the other connector's grid. Largest is by block count; a tie goes
        ///     to the other connector's own grid, then to the lowest entity id. Walks the construct on every call.
        /// </remarks>
        public static string NameOf(IMyShipConnector connector)
        {
            if (connector == null || connector.Status != MyShipConnectorStatus.Connected)
                return "";
            var near = connector.OtherConnector?.CubeGrid;
            if (near == null)
                return "";

            // A list of its own each read, so no two reads share one. Read on the game thread, as the game reads terminal properties.
            var grids = new List<IMyCubeGrid>();
            MyAPIGateway.GridGroups.GetGroup(near, GridLinkTypeEnum.Mechanical, grids);
            var largest = near;
            var most = BlockCount(near);
            foreach (var grid in grids)
            {
                var count = BlockCount(grid);
                if (count > most || (count == most && largest != near && grid.EntityId < largest.EntityId))
                {
                    largest = grid;
                    most = count;
                }
            }

            return largest.CustomName ?? "";
        }

        static int BlockCount(IMyCubeGrid grid) => (grid as MyCubeGrid)?.BlocksCount ?? 0;
    }
}
