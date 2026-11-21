using Mal.MdkModMixin.Network;

namespace SprocketConnector.Setup
{
    /// <summary>A connector's Keep clear setting, sent alone: by a player who has just set it, and by the server as it stands.</summary>
    /// <remarks>Sent apart from the lists, so a click in the terminal never carries lists that someone's screen is changing.</remarks>
    public struct KeepClearChange
    {
        /// <summary>The connector block, by entity id.</summary>
        public long Connector;

        /// <summary>1 where the connector keeps itself clear, 0 where it does not.</summary>
        public int On;

        /// <summary>Returns how many bytes <paramref name="change" /> takes on the wire.</summary>
        public static int SizeOf(ref KeepClearChange change) => sizeof(long) + sizeof(int);

        /// <summary>Writes <paramref name="change" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref KeepClearChange change, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(change.Connector, data, ref offset);
            ByteData.Write(change.On, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a change at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out KeepClearChange change)
        {
            var start = offset;
            change = new KeepClearChange();
            // A message cut short names no connector, and is dropped: no connector has entity id 0.
            if (!ByteData.TryReadInt64(data, ref offset, out change.Connector) || !ByteData.TryReadInt32(data, ref offset, out change.On))
                change.Connector = 0;
            return offset - start;
        }
    }
}
