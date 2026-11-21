namespace SprocketConnector.Moving
{
    /// <summary>The moves under way on the server, each from one docked construct to the other.</summary>
    public class MoveJobs
    {
        /// <summary>Starts moving what <paramref name="from" />'s offers and <paramref name="to" />'s requests allow, from the construct of the one to the other's.</summary>
        /// <remarks>On the server. A move already waiting or under way between the two, that way round, is that move.</remarks>
        public void Start(ConnectorBlock from, ConnectorBlock to)
        {
        }
    }
}
