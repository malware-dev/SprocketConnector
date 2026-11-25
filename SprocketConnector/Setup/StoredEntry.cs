using ProtoBuf;
using VRage.ObjectBuilders;

namespace SprocketConnector.Setup
{
    /// <summary>One entry of an offer or request list as it is stored on the block and sent over the network.</summary>
    /// <remarks>
    ///     A persisted format: a member's number, once used, is never used again or given another type, and the numbers of
    ///     <see cref="EntryLimit" /> and <see cref="ItemKind" /> never change.
    /// </remarks>
    [ProtoContract]
    public class StoredEntry
    {
        /// <summary>The item or gas, where the entry names one.</summary>
        [ProtoMember(1)]
        public SerializableDefinitionId What;

        /// <summary>Whether the entry covers the whole <see cref="Kind" /> rather than one item or gas.</summary>
        [ProtoMember(2)]
        public bool IsKind;

        /// <summary>The kind the entry covers, where <see cref="IsKind" /> is set.</summary>
        [ProtoMember(3)]
        public ItemKind Kind;

        /// <summary>How the entry limits what moves.</summary>
        [ProtoMember(4)]
        public EntryLimit Limit;

        /// <summary>The amount the limit applies.</summary>
        [ProtoMember(5)]
        public double Amount;
    }
}
