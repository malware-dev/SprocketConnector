namespace SprocketConnector.Setup
{
    /// <summary>How an entry limits what moves of its item or gas.</summary>
    /// <remarks>Stored by number in the block's saved setup: a value's number never changes once released.</remarks>
    public enum EntryLimit
    {
        /// <summary>No amount: in an only-these list all of it may move, in an all-except list none of it.</summary>
        None,

        /// <summary>A stock level: an offer keeps the amount back, a request fills up to the amount.</summary>
        Stock,

        /// <summary>A total over all transfers: the amount drops as things move, and the entry goes at zero.</summary>
        Total
    }
}
