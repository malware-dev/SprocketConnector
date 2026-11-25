namespace SprocketConnector.Setup
{
    /// <summary>What a <see cref="GroupLookup" /> says.</summary>
    public enum GroupLookupSays
    {
        /// <summary>From a player holding a connector's screen: what is the setup group of this name.</summary>
        Ask,

        /// <summary>From the server: the group, with its lists, now held for the asking player too.</summary>
        Shown,

        /// <summary>From the server: the construct has no group of this name, so naming it makes a new one.</summary>
        New,

        /// <summary>From the server: another player has the group's setup open.</summary>
        Held,

        /// <summary>From the server: the group's lists are too large to send, as only a setup edited outside the game can be.</summary>
        TooLarge,

        /// <summary>From the server: the lists sent as the screen closed were not kept, as the group they name was never shown to the player.</summary>
        Refused
    }
}
