namespace SprocketConnector.SetupScreen
{
    /// <summary>What was held down when a row of the picker was pressed, said as what it means rather than as which key it was.</summary>
    public enum HeldModifier
    {
        /// <summary>Nothing held: this one, and nothing else.</summary>
        Alone,

        /// <summary>Ctrl held: this one as well, or no longer, leaving the rest alone.</summary>
        Also,

        /// <summary>Shift held: everything listed from the last one pressed to this one.</summary>
        Through
    }
}
