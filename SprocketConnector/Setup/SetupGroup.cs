using System.Collections.Generic;
using VRage.Game.ModAPI;

namespace SprocketConnector.Setup
{
    /// <summary>A setup group on the server: the connectors of one construct that share one setup, under one name.</summary>
    public sealed class SetupGroup
    {
        /// <summary>Initializes a group named <paramref name="name" /> sharing <paramref name="setup" />.</summary>
        public SetupGroup(string name, ConnectorSetup setup, bool hasLists)
        {
            Name = name;
            Setup = setup;
            HasLists = hasLists;
        }

        /// <summary>The group's name, spelled as it was first given.</summary>
        public string Name { get; set; }

        /// <summary>The lists every connector of the group moves by; its switches are unused, as each connector keeps its own.</summary>
        public ConnectorSetup Setup { get; }

        /// <summary>Whether the lists came from a save or an edit, rather than being made empty for a group no hero was found for yet.</summary>
        public bool HasLists { get; set; }

        /// <summary>The connectors of the group, as last sorted.</summary>
        public readonly List<ConnectorBlock> Members = new List<ConnectorBlock>();

        /// <summary>The connector whose storage keeps the group's lists.</summary>
        public ConnectorBlock Hero { get; set; }

        /// <summary>The game's group of the construct's grids, as last sorted.</summary>
        public IMyGridGroupData Construct { get; set; }

        /// <summary>The construct's name as last sorted: the name of its largest grid.</summary>
        public string ConstructName { get; set; }

        /// <summary>How many blocks the construct had as last sorted, which decides which construct's group keeps its name when two join.</summary>
        public int ConstructBlocks { get; set; }
    }
}
