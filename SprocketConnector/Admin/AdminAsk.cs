using Mal.MdkModMixin.Network;

namespace SprocketConnector.Admin
{
    /// <summary>An admin's ask of the server: to be told the stats each second, to be told no more, or to change the moving budget.</summary>
    public struct AdminAsk
    {
        /// <summary>The ask: <see cref="Watch" />, <see cref="Leave" /> or <see cref="Budget" />.</summary>
        public int Kind;

        /// <summary>The milliseconds of a tick asked for moving, in a <see cref="Budget" /> ask.</summary>
        public double MillisecondsPerTick;

        /// <summary>The kind of an ask to be told the stats each second.</summary>
        public const int Watch = 1;

        /// <summary>The kind of an ask to be told the stats no more.</summary>
        public const int Leave = 2;

        /// <summary>The kind of an ask to change the moving budget.</summary>
        public const int Budget = 3;

        /// <summary>Returns how many bytes <paramref name="ask" /> takes on the wire.</summary>
        public static int SizeOf(ref AdminAsk ask) => sizeof(int) + sizeof(double);

        /// <summary>Writes <paramref name="ask" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref AdminAsk ask, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(ask.Kind, data, ref offset);
            ByteData.Write(ask.MillisecondsPerTick, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads an ask at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out AdminAsk ask)
        {
            var start = offset;
            ask = new AdminAsk();
            // A message cut short asks nothing, and is dropped.
            if (!ByteData.TryReadInt32(data, ref offset, out ask.Kind) || !ByteData.TryReadDouble(data, ref offset, out ask.MillisecondsPerTick))
                ask.Kind = 0;
            return offset - start;
        }
    }
}
