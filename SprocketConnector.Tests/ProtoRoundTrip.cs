using System;
using System.IO;
using ProtoBuf;
using ProtoBuf.Meta;

namespace SprocketConnector.Tests
{
    /// <summary>Sends a stored form through protobuf and back, as the game's serializer does with the same library.</summary>
    /// <remarks>
    ///     The game installs the library's model as it starts; outside it there is none until one is made, and making one
    ///     replaces the library's default for the whole process, so it is made once (as Sprocket's simulator does).
    /// </remarks>
    public static class ProtoRoundTrip
    {
        static readonly Lazy<TypeModel> Model = new Lazy<TypeModel>(() => RuntimeTypeModel.Create(true));

        /// <summary>Returns <paramref name="stored" /> serialized and read back.</summary>
        public static T Of<T>(T stored)
        {
            var unused = Model.Value;
            using (var stream = new MemoryStream())
            {
                Serializer.Serialize(stream, stored);
                stream.Position = 0;
                return Serializer.Deserialize<T>(stream);
            }
        }
    }
}
