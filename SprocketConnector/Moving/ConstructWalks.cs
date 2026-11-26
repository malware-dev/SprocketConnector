using System.Collections.Generic;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>The walks over constructs' blocks made this tick, shared by every listing of the same construct in the tick.</summary>
    /// <remarks>
    ///     Many ships docking at one base list it in the same ticks: one walk over its blocks serves them all (performance game
    ///     test, 2026-11-26: 40 ships at a base of 1600 containers). A walk is kept only for the tick it was made in.
    /// </remarks>
    public class ConstructWalks
    {
        readonly Dictionary<IMyGridGroupData, ConstructWalk> _walks = new Dictionary<IMyGridGroupData, ConstructWalk>();
        readonly WorkCounts _counts;
        int _frame = -1;

        /// <summary>Initializes the walks, noting each one made in <paramref name="counts" />.</summary>
        public ConstructWalks(WorkCounts counts)
        {
            _counts = counts;
        }

        /// <summary>Returns the walk over the construct <paramref name="grid" /> is on, made this tick, walking it where none was.</summary>
        public ConstructWalk Of(IMyCubeGrid grid)
        {
            var frame = MyAPIGateway.Session.GameplayFrameCounter;
            if (frame != _frame)
            {
                _walks.Clear();
                _frame = frame;
            }

            var group = MyAPIGateway.GridGroups.GetGridGroup(GridLinkTypeEnum.Mechanical, grid);
            ConstructWalk walk;
            if (group != null && _walks.TryGetValue(group, out walk))
                return walk;
            _counts.Walks++;
            walk = new ConstructWalk(grid);
            if (group != null)
                _walks[group] = walk;
            return walk;
        }
    }
}
