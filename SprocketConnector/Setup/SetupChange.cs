using Mal.MdkModMixin.Network;

namespace SprocketConnector.Setup
{
    /// <summary>A connector's setup, sent by a player to the server as its screen closes, and by the server to the players as the connector stores it.</summary>
    public struct SetupChange
    {
        /// <summary>The connector block, by entity id.</summary>
        public long Connector;

        /// <summary>The setup, a <see cref="StoredSetup" /> as <see cref="GameBinary.Pack{T}" /> packs it.</summary>
        public string Setup;

        /// <summary>Returns how many bytes <paramref name="change" /> takes on the wire.</summary>
        public static int SizeOf(ref SetupChange change) => sizeof(long) + ByteData.SizeOfString(change.Setup);

        /// <summary>Writes <paramref name="change" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref SetupChange change, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(change.Connector, data, ref offset);
            ByteData.WriteString(change.Setup, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a change at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out SetupChange change)
        {
            var start = offset;
            change = new SetupChange();
            ByteData.TryReadInt64(data, ref offset, out change.Connector);
            ByteData.TryReadString(data, ref offset, out change.Setup);
            return offset - start;
        }
    }
}
