namespace SprocketConnector.Moving
{
    /// <summary>Which way a press on a connector moves things.</summary>
    /// <remarks>The numbers travel on the network: a value, once released, keeps its meaning.</remarks>
    public enum MoveDirection
    {
        /// <summary>From the connector's construct to the docked one.</summary>
        Push = 0,

        /// <summary>From the docked construct to the connector's.</summary>
        Pull = 1
    }
}
