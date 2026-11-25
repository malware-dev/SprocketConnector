using System;
using Sandbox.ModAPI;

namespace SprocketConnector
{
    /// <summary>The game's binary serialization, as base 64 text, which a block's and an entity's storage hold.</summary>
    public static class GameBinary
    {
        /// <summary>Returns <paramref name="stored" />, a type marked for the game's serializer, as text.</summary>
        public static string Pack<T>(T stored) => Convert.ToBase64String(MyAPIGateway.Utilities.SerializeToBinary(stored));

        /// <summary>Returns what <paramref name="text" /> holds, or null where it holds nothing that reads as one.</summary>
        public static T Unpack<T>(string text) where T : class
        {
            if (string.IsNullOrEmpty(text))
                return null;
            try
            {
                return MyAPIGateway.Utilities.SerializeFromBinary<T>(Convert.FromBase64String(text));
            }
            catch (Exception)
            {
                // Damaged, or written by something else under the same key: read as nothing.
                return null;
            }
        }
    }
}
