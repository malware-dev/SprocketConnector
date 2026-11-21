namespace SprocketConnector.Setup
{
    /// <summary>What a message about a connector's setup screen says: one player at a time has it open.</summary>
    public enum SetupHoldSays
    {
        /// <summary>From a player: may I open the screen.</summary>
        Open,

        /// <summary>From a player: I have closed the screen.</summary>
        Close,

        /// <summary>From the server: yes, the screen is yours until you close it.</summary>
        Yes,

        /// <summary>From the server: no, another player has it open.</summary>
        No
    }
}
