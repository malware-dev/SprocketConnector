using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>Two connectors locked to each other: the record of each direction between their constructs, for as long as they stay locked.</summary>
    /// <remarks>
    ///     Made as the pair locks, or as the world's load window ends for a pair restored on loading, and dropped as it
    ///     unlocks. Trading and the two becoming one construct raise nothing a mod sees, so they are looked at on the pair's
    ///     own shift, once in a hundred ticks.
    /// </remarks>
    public sealed class DockedPair
    {
        /// <summary>Initializes the pair of <paramref name="a" /> and <paramref name="b" />, learning across it in <paramref name="cache" />.</summary>
        public DockedPair(ConnectorBlock a, ConnectorBlock b, PairCache cache)
        {
            A = a;
            B = b;
            Cache = cache;
        }

        /// <summary>The first connector, as the pair was found.</summary>
        public ConnectorBlock A { get; }

        /// <summary>The second connector.</summary>
        public ConnectorBlock B { get; }

        /// <summary>What moving across the pair has learned of its conveyors.</summary>
        public PairCache Cache { get; }

        /// <summary>The record of the direction from A's construct to B's.</summary>
        public MoveJob AToB { get; set; }

        /// <summary>The record of the direction from B's construct to A's.</summary>
        public MoveJob BToA { get; set; }

        /// <summary>The pair's own look at trading and constructs, once in a hundred ticks.</summary>
        public Shift Check { get; set; }

        /// <summary>Whether the pair has unlocked and its records are gone.</summary>
        public bool IsDropped { get; set; }

        /// <summary>Whether either connector trades, as last looked at: the game moves nothing across it.</summary>
        public bool IsTrading { get; private set; }

        /// <summary>Whether the two connectors are on one construct, as last looked at: there is no other side to move to.</summary>
        public bool IsOneConstruct { get; private set; }

        /// <summary>Returns true if items may move across the pair, as last looked at.</summary>
        public bool IsUsable => !IsTrading && !IsOneConstruct;

        /// <summary>Returns true while the two connectors are whole and locked to each other.</summary>
        public bool IsLocked =>
            !A.Block.MarkedForClose && !B.Block.MarkedForClose && A.Block.OtherConnector == B.Block && B.Block.OtherConnector == A.Block
            && A.Block.Status == Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected;

        /// <summary>Looks at trading and constructs again; returns true if either changed.</summary>
        public bool LookAgain()
        {
            var isTrading = PairCache.IsTrading(A.Block) || PairCache.IsTrading(B.Block);
            var isOneConstruct = MyAPIGateway.GridGroups.HasConnection(A.Block.CubeGrid, B.Block.CubeGrid, GridLinkTypeEnum.Mechanical);
            var isChanged = isTrading != IsTrading || isOneConstruct != IsOneConstruct;
            IsTrading = isTrading;
            IsOneConstruct = isOneConstruct;
            return isChanged;
        }

        /// <summary>Returns true if <paramref name="connector" /> is one of the pair's.</summary>
        public bool Has(ConnectorBlock connector) => A == connector || B == connector;
    }
}
