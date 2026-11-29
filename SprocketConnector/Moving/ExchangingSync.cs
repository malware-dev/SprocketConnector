using System.Collections.Generic;
using Mal.MdkModMixin.Network;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>Tells every player whether each connector is exchanging, which only the server knows.</summary>
    /// <remarks>
    ///     The server tells every player as a connector starts or stops exchanging; a player's machine asks once for each
    ///     connector as it first updates there, so a player joining, or a grid streaming in, learns it too. Only one exchanging
    ///     is answered: a connector is not exchanging until told.
    /// </remarks>
    public class ExchangingSync
    {
        readonly NetworkChannel _channel;
        readonly bool _isServer;
        readonly List<IMyPlayer> _players = new List<IMyPlayer>();

        /// <summary>Initializes the sync on <paramref name="channel" />, which must carry the types <see cref="Carry" /> adds.</summary>
        public ExchangingSync(NetworkChannel channel)
        {
            _channel = channel;
            _isServer = NetworkChannel.Network.IsServer;
            _channel.ListenFor<ExchangingState>(Heard);
        }

        /// <summary>Adds the message types the sync sends to <paramref name="builder" />.</summary>
        public static NetworkChannel.Builder Carry(NetworkChannel.Builder builder) =>
            builder.UsingModel<ExchangingState>(ExchangingState.SizeOf, ExchangingState.Read, ExchangingState.Write);

        /// <summary>Stops listening.</summary>
        public void Close() => _channel.StopListeningFor<ExchangingState>(Heard);

        /// <summary>Tells every player that <paramref name="connector" />, on the server, has started or stopped exchanging.</summary>
        public void Tell(ConnectorBlock connector)
        {
            var state = StateOf(connector);
            _players.Clear();
            MyAPIGateway.Players.GetPlayers(_players);
            var self = MyAPIGateway.Multiplayer.MyId;
            foreach (var player in _players)
            {
                if (player.SteamUserId != self && !player.IsBot)
                    _channel.Send(state, player.SteamUserId, true);
            }
        }

        /// <summary>Asks the server whether <paramref name="connector" />, just come to this player's machine, is exchanging.</summary>
        public void Ask(ConnectorBlock connector)
        {
            if (!_isServer)
                _channel.SendToServer(new ExchangingState { Connector = connector.Block.EntityId }, true);
        }

        static ExchangingState StateOf(ConnectorBlock connector) =>
            new ExchangingState { Connector = connector.Block.EntityId, On = connector.IsExchanging ? 1 : 0 };

        void Heard(ushort channelId, ExchangingState state, ulong sender, bool fromServer)
        {
            var connector = ConnectorBlock.Of(MyAPIGateway.Entities.GetEntityById(state.Connector) as IMyTerminalBlock);
            if (connector == null)
                return;
            if (_isServer)
            {
                if (connector.IsExchanging)
                    _channel.Send(StateOf(connector), sender, true);
                return;
            }

            if (fromServer)
                connector.IsExchanging = state.On != 0;
        }
    }
}
