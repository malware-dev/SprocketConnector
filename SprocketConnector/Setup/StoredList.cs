using System.Collections.Generic;
using ProtoBuf;

namespace SprocketConnector.Setup
{
    /// <summary>An offer or request list as it is stored on the block and sent over the network.</summary>
    /// <remarks>A persisted format: a member's number, once used, is never used again or given another type.</remarks>
    [ProtoContract]
    public class StoredList
    {
        /// <summary>Whether the list names what is left out rather than what is in.</summary>
        [ProtoMember(1)]
        public bool IsAllExcept;

        /// <summary>The list's entries, or null for none.</summary>
        [ProtoMember(2)]
        public List<StoredEntry> Entries;
    }
}
