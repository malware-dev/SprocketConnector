using System;
using Mal.MdkModMixin.Network;

namespace SprocketConnector.Moving
{
    /// <summary>A Push or Pull pressed on a player's own toolbar, sent to the server, which does the moving.</summary>
    /// <remarks>Only a player's toolbar runs an action on the player's machine; every other way of pressing runs on the server.</remarks>
    public struct MoveRequest
    {
        /// <summary>The connector pressed, by entity id.</summary>
        public long Connector;

        /// <summary>Which way.</summary>
        public MoveDirection Direction;

        /// <summary>Returns how many bytes <paramref name="request" /> takes on the wire.</summary>
        public static int SizeOf(ref MoveRequest request) => sizeof(long) + sizeof(int);

        /// <summary>Writes <paramref name="request" /> at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Write(ref MoveRequest request, byte[] data, ref int offset)
        {
            var start = offset;
            ByteData.Write(request.Connector, data, ref offset);
            ByteData.Write((int)request.Direction, data, ref offset);
            return offset - start;
        }

        /// <summary>Reads a request at <paramref name="offset" />, and returns how many bytes it took.</summary>
        public static int Read(byte[] data, ref int offset, out MoveRequest request)
        {
            var start = offset;
            request = new MoveRequest();
            int direction;
            // A message cut short, or naming a direction this version does not know, names no connector, and is dropped: no
            // connector has entity id 0.
            if (!ByteData.TryReadInt64(data, ref offset, out request.Connector) || !ByteData.TryReadInt32(data, ref offset, out direction)
                || !Enum.IsDefined(typeof(MoveDirection), direction))
                request.Connector = 0;
            else
                request.Direction = (MoveDirection)direction;
            return offset - start;
        }
    }
}
