namespace SprocketConnector.Moving
{
    /// <summary>A press still being carried out as the world saved: its two connectors, that way round.</summary>
    public struct SavedMove
    {
        /// <summary>Initializes a saved press.</summary>
        public SavedMove(long from, long to)
        {
            From = from;
            To = to;
        }

        /// <summary>The entity id of the connector whose construct items leave.</summary>
        public long From { get; }

        /// <summary>The entity id of the connector whose construct items go to.</summary>
        public long To { get; }
    }
}
