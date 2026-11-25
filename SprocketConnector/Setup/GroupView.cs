using ProtoBuf;

namespace SprocketConnector.Setup
{
    /// <summary>One setup group of a construct as the setup screen shows it.</summary>
    /// <remarks>Sent over the network only, never stored.</remarks>
    [ProtoContract]
    public class GroupView
    {
        /// <summary>The group's name.</summary>
        [ProtoMember(1)]
        public string Name;

        /// <summary>The group's lists, or null where they are not sent: a screen opening is sent its own group's alone.</summary>
        [ProtoMember(2)]
        public StoredSetup Lists;

        /// <summary>How many connectors share the group's setup.</summary>
        [ProtoMember(3)]
        public int Members;
    }
}
