using SprocketConnector.Setup;

namespace SprocketConnector.SetupScreen
{
    /// <summary>The names players see for the kinds of items, in their own language.</summary>
    public static class KindNames
    {
        /// <summary>Returns the name of <paramref name="kind" /> as a heading, such as "Ingots".</summary>
        public static string Heading(ItemKind kind) => Texts.Get("SprocketConnector.Kind." + kind);

        /// <summary>Returns the name of an entry covering every item of <paramref name="kind" />, such as "All ingots".</summary>
        public static string AllOf(ItemKind kind) => Texts.Get("SprocketConnector.Kind.All" + kind);
    }
}
