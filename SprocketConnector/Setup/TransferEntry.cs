using VRage.Game;

namespace SprocketConnector.Setup
{
    /// <summary>One item or gas, or one whole kind of them, in an offer or request list, with its limit.</summary>
    public class TransferEntry
    {
        /// <summary>The item or gas, by definition id; unused where <see cref="Kind" /> is set.</summary>
        public MyDefinitionId What;

        /// <summary>The whole kind the entry covers, or null where it names one item or gas.</summary>
        /// <remarks>
        ///     A kind covers every item of it when things move, so items a mod adds later belong to it too. It moves all or
        ///     nothing, so its limit is always <see cref="EntryLimit.None" />. An edit never puts a kind and single items of it in one list; a setup read from storage keeps what it holds.
        /// </remarks>
        public ItemKind? Kind;

        /// <summary>How the entry limits what moves.</summary>
        public EntryLimit Limit;

        /// <summary>The amount the limit applies, unused with <see cref="EntryLimit.None" />.</summary>
        /// <remarks>
        ///     For an item, a count (kilograms for ores and ingots). For a gas, a fill percentage with
        ///     <see cref="EntryLimit.Stock" /> and litres with <see cref="EntryLimit.Total" />. Unused for a kind.
        /// </remarks>
        public double Amount;

        /// <summary>Returns true if the entry covers a whole kind rather than one item or gas.</summary>
        public bool IsKind => Kind.HasValue;

        /// <summary>Returns true if the entry names the same item, gas or kind as <paramref name="other" />.</summary>
        public bool SameAs(TransferEntry other) => IsKind ? other.Kind == Kind : !other.IsKind && other.What == What;
    }
}