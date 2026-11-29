namespace SprocketConnector.Moving
{
    /// <summary>How a press of Push or Pull stopped being carried out.</summary>
    public enum PressEnd
    {
        /// <summary>Everything the lists allowed has moved, or nothing was left to.</summary>
        Done,

        /// <summary>The connectors unlocked, or their constructs became one.</summary>
        Undocked,

        /// <summary>One of the two connectors trades, so nothing crosses it.</summary>
        Trading,

        /// <summary>The sending connector offers nothing, or the receiving one requests nothing.</summary>
        NothingListed,

        /// <summary>The press was stopped before it was carried out.</summary>
        Stopped
    }
}
