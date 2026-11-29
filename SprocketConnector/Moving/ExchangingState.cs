using Mal.MdkModMixin.Network;

namespace SprocketConnector.Moving
{
    /// <summary>Whether a connector is exchanging: from the server, as it stands; from a player, an ask for it.</summary>
    public struct ExchangingState
    {
        /// <summary>The connector block, by entity id.</summary>
        public long Connector;

        /// <summary>1 where the connector is exchanging, 0 where it is not; unused in an ask.</summary>
        public int On;

        /// <summary>Returns how many bytes <paramref name="state" /> takes on the wire.</summary>
        public static int SizeOf(ref ExchangingState state) => sizeof(long) + sizeof(int);

        /// <summary>Writes <paramref name="state" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref ExchangingState state, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(state.Connector, data, ref offset);
            ByteData.Write(state.On, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a state at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out ExchangingState state)
        {
            var start = offset;
            state = new ExchangingState();
            // A message cut short names no connector, and is dropped: no connector has entity id 0.
            if (!ByteData.TryReadInt64(data, ref offset, out state.Connector) || !ByteData.TryReadInt32(data, ref offset, out state.On))
                state.Connector = 0;
            return offset - start;
        }
    }
}
