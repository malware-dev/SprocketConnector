namespace SprocketConnector.Setup
{
    /// <summary>A connector's on/off settings that live in its terminal rather than on the setup screen.</summary>
    /// <remarks>The numbers travel on the network: a value, once released, keeps its meaning.</remarks>
    public enum SetupSwitch
    {
        /// <summary>Whatever lands in the connector is moved on to its construct.</summary>
        KeepClear = 0,

        /// <summary>The connector exchanges by itself as it locks.</summary>
        Automatic = 1
    }
}
