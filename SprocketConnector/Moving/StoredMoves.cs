using System.Collections.Generic;
using ProtoBuf;

namespace SprocketConnector.Moving
{
    /// <summary>The presses being carried out as they are saved with the world, on the mod's carrier.</summary>
    /// <remarks>A persisted format: a member's number, once used, is never used again or given another type.</remarks>
    [ProtoContract]
    public class StoredMoves
    {
        /// <summary>The presses, or null for none.</summary>
        [ProtoMember(1)]
        public List<Move> Moves;

        /// <summary>One press: its connectors by entity id.</summary>
        [ProtoContract]
        public class Move
        {
            /// <summary>The entity id of the connector whose construct items leave.</summary>
            [ProtoMember(1)]
            public long From;

            /// <summary>The entity id of the connector whose construct items go to.</summary>
            [ProtoMember(2)]
            public long To;
        }
    }
}
