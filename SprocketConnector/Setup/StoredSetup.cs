using ProtoBuf;

namespace SprocketConnector.Setup
{
    /// <summary>A connector's setup as it is stored on the block and sent over the network: its group, its switches, and the group's lists where it keeps them.</summary>
    /// <remarks>
    ///     A persisted format: a member's number, once used, is never used again or given another type. Only the group's hero
    ///     keeps the lists; the other connectors of the group store none.
    /// </remarks>
    [ProtoContract]
    public class StoredSetup
    {
        /// <summary>The connector's setup group, or null for Default.</summary>
        [ProtoMember(5)]
        public string Group;

        /// <summary>Whether the connector keeps its own inventory clear.</summary>
        [ProtoMember(1)]
        public bool KeepsClear;

        /// <summary>Whether the connector has Automatic off.</summary>
        [ProtoMember(2)]
        public bool IsManual;

        /// <summary>What the connector offers.</summary>
        [ProtoMember(3)]
        public StoredList Offers;

        /// <summary>What the connector requests.</summary>
        [ProtoMember(4)]
        public StoredList Requests;
    }
}
