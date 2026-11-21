using Sandbox.ModAPI;

namespace SprocketConnector
{
    /// <summary>Who may use a connector, by the game's own rule for terminal access.</summary>
    public static class Access
    {
        /// <summary>Returns true if the player with Steam id <paramref name="player" /> has terminal access to <paramref name="block" />.</summary>
        /// <remarks>Asked on the server of a player's message, by the sender the network reports, never an id in the message.</remarks>
        public static bool MayUse(IMyTerminalBlock block, ulong player)
        {
            var identity = MyAPIGateway.Players.TryGetIdentityId(player);
            return identity != 0 && block.HasPlayerAccess(identity);
        }
    }
}
