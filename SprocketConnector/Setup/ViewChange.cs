using Mal.MdkModMixin.Network;

namespace SprocketConnector.Setup
{
    /// <summary>What the setup screen of a connector is to show, sent by the server to the player it lets open it.</summary>
    public struct ViewChange
    {
        /// <summary>The connector block, by entity id.</summary>
        public long Connector;

        /// <summary>The view, a <see cref="SetupView" /> as <see cref="GameBinary.Pack{T}" /> packs it.</summary>
        public string View;

        /// <summary>Returns how many bytes <paramref name="change" /> takes on the wire.</summary>
        public static int SizeOf(ref ViewChange change) => sizeof(long) + ByteData.SizeOfString(change.View);

        /// <summary>Writes <paramref name="change" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref ViewChange change, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(change.Connector, data, ref offset);
            ByteData.WriteString(change.View, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a view at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out ViewChange change)
        {
            var start = offset;
            change = new ViewChange();
            ByteData.TryReadInt64(data, ref offset, out change.Connector);
            ByteData.TryReadString(data, ref offset, out change.View);
            return offset - start;
        }
    }
}
