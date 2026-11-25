using System.Collections.Generic;
using ProtoBuf;

namespace SprocketConnector.Setup
{
    /// <summary>What the setup screen shows of a connector's setup group, sent by the server to the player opening it.</summary>
    /// <remarks>Sent over the network only, never stored.</remarks>
    [ProtoContract]
    public class SetupView
    {
        /// <summary>The connector's setup group, by name.</summary>
        [ProtoMember(1)]
        public string Group;

        /// <summary>The groups of the connector's construct, its own among them.</summary>
        [ProtoMember(2)]
        public List<GroupView> Groups;

        /// <summary>The construct's name: the name of its largest grid.</summary>
        [ProtoMember(3)]
        public string Construct;

        /// <summary>Returns the group named <paramref name="name" />, or null where the construct has none.</summary>
        public GroupView Find(string name)
        {
            if (Groups == null)
                return null;
            foreach (var group in Groups)
            {
                if (group != null && GroupNames.AreSame(group.Name, name))
                    return group;
            }

            return null;
        }
    }
}
