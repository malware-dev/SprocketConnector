using Mal.MdkModMixin.Network;

namespace SprocketConnector.Admin
{
    /// <summary>What the mod costs the server over the last second, and its moving budget, as the server tells an admin.</summary>
    public struct AdminStats
    {
        /// <summary>How many milliseconds of a tick moving may take.</summary>
        public double MillisecondsPerTick;

        /// <summary>The mod's update over the last second, on average a tick, in milliseconds.</summary>
        public float AverageMilliseconds;

        /// <summary>The mod's longest update over the last second, in milliseconds.</summary>
        public float LongestMilliseconds;

        /// <summary>How many ticks the last second held.</summary>
        public int Ticks;

        /// <summary>How many of those ticks moving stopped with more to do.</summary>
        public int LimitedTicks;

        /// <summary>How many transfers were tried over the last second.</summary>
        public int Transfers;

        /// <summary>How many connector pairs are locked to each other.</summary>
        public int DockedPairs;

        /// <summary>How many locked pairs are exchanging.</summary>
        public int ExchangingPairs;

        /// <summary>Returns how many bytes <paramref name="stats" /> takes on the wire.</summary>
        public static int SizeOf(ref AdminStats stats) => sizeof(double) + 2 * sizeof(float) + 5 * sizeof(int);

        /// <summary>Writes <paramref name="stats" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref AdminStats stats, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(stats.MillisecondsPerTick, data, ref offset);
            ByteData.Write(stats.AverageMilliseconds, data, ref offset);
            ByteData.Write(stats.LongestMilliseconds, data, ref offset);
            ByteData.Write(stats.Ticks, data, ref offset);
            ByteData.Write(stats.LimitedTicks, data, ref offset);
            ByteData.Write(stats.Transfers, data, ref offset);
            ByteData.Write(stats.DockedPairs, data, ref offset);
            ByteData.Write(stats.ExchangingPairs, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads stats at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out AdminStats stats)
        {
            var start = offset;
            stats = new AdminStats();
            // A message cut short holds no ticks, and is dropped.
            if (!ByteData.TryReadDouble(data, ref offset, out stats.MillisecondsPerTick)
                || !ByteData.TryReadFloat(data, ref offset, out stats.AverageMilliseconds)
                || !ByteData.TryReadFloat(data, ref offset, out stats.LongestMilliseconds)
                || !ByteData.TryReadInt32(data, ref offset, out stats.Ticks)
                || !ByteData.TryReadInt32(data, ref offset, out stats.LimitedTicks)
                || !ByteData.TryReadInt32(data, ref offset, out stats.Transfers)
                || !ByteData.TryReadInt32(data, ref offset, out stats.DockedPairs)
                || !ByteData.TryReadInt32(data, ref offset, out stats.ExchangingPairs))
                stats.Ticks = 0;
            return offset - start;
        }
    }
}
