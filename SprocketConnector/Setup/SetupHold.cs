using System;
using Mal.MdkModMixin.Network;

namespace SprocketConnector.Setup
{
    /// <summary>A message about a connector's setup screen, which one player at a time has open.</summary>
    public struct SetupHold
    {
        /// <summary>The connector block, by entity id.</summary>
        public long Connector;

        /// <summary>What the message says.</summary>
        public SetupHoldSays Says;

        /// <summary>The number of the ask: counted up by the asking machine, and echoed in the server's answer, so an answer to an earlier ask is told apart.</summary>
        public int Ask;

        /// <summary>Returns how many bytes <paramref name="hold" /> takes on the wire.</summary>
        public static int SizeOf(ref SetupHold hold) => sizeof(long) + sizeof(int) + sizeof(int);

        /// <summary>Writes <paramref name="hold" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref SetupHold hold, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(hold.Connector, data, ref offset);
            ByteData.Write((int)hold.Says, data, ref offset);
            ByteData.Write(hold.Ask, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a message at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out SetupHold hold)
        {
            var start = offset;
            hold = new SetupHold();
            int says;
            // A message cut short, or saying something this version does not know, as a newer one might, names no connector,
            // and is dropped: no connector has entity id 0.
            if (!ByteData.TryReadInt64(data, ref offset, out hold.Connector) || !ByteData.TryReadInt32(data, ref offset, out says)
                || !ByteData.TryReadInt32(data, ref offset, out hold.Ask) || !Enum.IsDefined(typeof(SetupHoldSays), says))
            {
                hold.Connector = 0;
                return offset - start;
            }

            hold.Says = (SetupHoldSays)says;
            return offset - start;
        }
    }
}