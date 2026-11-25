using Mal.MdkModMixin.Network;

namespace SprocketConnector.Setup
{
    /// <summary>A setup screen asking the server for a setup group by name, or the server's answer.</summary>
    public struct GroupLookup
    {
        /// <summary>The connector block whose screen asks, by entity id.</summary>
        public long Connector;

        /// <summary>The group's name, as typed or picked.</summary>
        public string Group;

        /// <summary>What the message says.</summary>
        public GroupLookupSays Says;

        /// <summary>The group, a <see cref="GroupView" /> as <see cref="GameBinary.Pack{T}" /> packs it, in a <see cref="GroupLookupSays.Shown" /> answer only.</summary>
        public string View;

        /// <summary>Returns how many bytes <paramref name="lookup" /> takes on the wire.</summary>
        public static int SizeOf(ref GroupLookup lookup) =>
            sizeof(long) + ByteData.SizeOfString(lookup.Group) + sizeof(int) + ByteData.SizeOfString(lookup.View);

        /// <summary>Writes <paramref name="lookup" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref GroupLookup lookup, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(lookup.Connector, data, ref offset);
            ByteData.WriteString(lookup.Group, data, ref offset);
            ByteData.Write((int)lookup.Says, data, ref offset);
            ByteData.WriteString(lookup.View, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a lookup at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out GroupLookup lookup)
        {
            var start = offset;
            lookup = new GroupLookup();
            int says;
            // A message cut short, or saying what this version does not know, reads as no connector, and is dropped.
            if (!ByteData.TryReadInt64(data, ref offset, out lookup.Connector) || !ByteData.TryReadString(data, ref offset, out lookup.Group)
                || !ByteData.TryReadInt32(data, ref offset, out says) || !System.Enum.IsDefined(typeof(GroupLookupSays), says))
                lookup.Connector = 0;
            else
            {
                lookup.Says = (GroupLookupSays)says;
                ByteData.TryReadString(data, ref offset, out lookup.View);
            }
            return offset - start;
        }
    }
}
