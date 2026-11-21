using System;
using Mal.MdkModMixin.Network;

namespace SprocketConnector.Setup
{
    /// <summary>One of a connector's terminal switches, sent alone: by a player who has just set it, and by the server as it stands.</summary>
    /// <remarks>Sent apart from the lists, so a click in the terminal never carries lists that someone's screen is changing.</remarks>
    public struct SwitchChange
    {
        /// <summary>The connector block, by entity id.</summary>
        public long Connector;

        /// <summary>Which switch.</summary>
        public SetupSwitch Switch;

        /// <summary>1 where the switch is on, 0 where it is off.</summary>
        public int On;

        /// <summary>Returns how many bytes <paramref name="change" /> takes on the wire.</summary>
        public static int SizeOf(ref SwitchChange change) => sizeof(long) + sizeof(int) + sizeof(int);

        /// <summary>Writes <paramref name="change" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref SwitchChange change, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(change.Connector, data, ref offset);
            ByteData.Write((int)change.Switch, data, ref offset);
            ByteData.Write(change.On, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a change at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out SwitchChange change)
        {
            var start = offset;
            change = new SwitchChange();
            int which;
            // A message cut short, or naming a switch this version does not know, names no connector, and is dropped: no
            // connector has entity id 0.
            if (!ByteData.TryReadInt64(data, ref offset, out change.Connector) || !ByteData.TryReadInt32(data, ref offset, out which)
                || !ByteData.TryReadInt32(data, ref offset, out change.On) || !Enum.IsDefined(typeof(SetupSwitch), which))
                change.Connector = 0;
            else
                change.Switch = (SetupSwitch)which;
            return offset - start;
        }
    }
}
