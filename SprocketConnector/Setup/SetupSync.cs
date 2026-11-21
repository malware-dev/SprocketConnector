using System;
using System.Collections.Generic;
using Mal.MdkModMixin.Network;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace SprocketConnector.Setup
{
    /// <summary>Keeps every machine's copy of the connectors' setups the same as the server's.</summary>
    /// <remarks>
    ///     The server holds the setup that counts: it is the one moving items. The lists change only from the player holding
    ///     the connector's setup screen, as it closes; Keep clear changes from the terminal, on its own. Only players with
    ///     access to a connector change it; every player is told it. A player joining has it from the grid's storage, which
    ///     the server writes as it streams the grid out, so nothing is asked for.
    /// </remarks>
    public class SetupSync
    {


        readonly NetworkChannel _channel;
        readonly SetupHolds _holds;
        readonly bool _isServer;
        readonly List<IMyPlayer> _players = new List<IMyPlayer>();

        /// <summary>
        ///     Initializes the sync on <paramref name="channel" />, which must carry the types <see cref="Carry" /> adds; list
        ///     changes are taken only from the player <paramref name="holds" /> says holds the screen.
        /// </summary>
        public SetupSync(NetworkChannel channel, SetupHolds holds)
        {
            _channel = channel;
            _holds = holds;
            _isServer = NetworkChannel.Network.IsServer;
            _channel.ListenFor<SetupChange>(Changed);
            _channel.ListenFor<KeepClearChange>(KeepClearChanged);
            if (_isServer)
            {
                // Letting a player open the screen sends them the setup as the server holds it first, so the draft is never made from an old copy.
                _holds.Opening += (connector, player) =>
                {
                    var block = Find(connector);
                    if (block != null && player != MyAPIGateway.Multiplayer.MyId)
                        SendSetup(block, player);
                };
            }
        }

        /// <summary>Raised as a setup or Keep clear setting from elsewhere is applied on this machine, so an open terminal shows its Keep clear.</summary>
        public event Action KeepClearShown;

        /// <summary>Adds the message types the sync sends to <paramref name="builder" />.</summary>
        public static NetworkChannel.Builder Carry(NetworkChannel.Builder builder)
        {
            return builder
                .UsingModel<SetupChange>(SetupChange.SizeOf, SetupChange.Read, SetupChange.Write)
                .UsingModel<KeepClearChange>(KeepClearChange.SizeOf, KeepClearChange.Read, KeepClearChange.Write);
        }

        /// <summary>Stops listening.</summary>
        public void Close()
        {
            _channel.StopListeningFor<SetupChange>(Changed);
            _channel.StopListeningFor<KeepClearChange>(KeepClearChanged);
        }

        /// <summary>Sends <paramref name="lists" />, a setup just edited on this machine's setup screen, to be taken for <paramref name="connector" />'s lists.</summary>
        /// <remarks>
        ///     Called before the screen's hold is let go, which the server needs to take the lists. A player's machine applies
        ///     nothing itself: it takes the lists as the server sends them back, so a refusal never leaves it out of step.
        /// </remarks>
        public void ShareLists(ConnectorBlock connector, string lists)
        {
            if (!_isServer)
            {
                _channel.SendToServer(new SetupChange { Connector = connector.Block.EntityId, Setup = lists }, true);
                return;
            }

            ApplyLists(connector, lists);
            SendSetupToAll(connector);
        }

        // The lists are the screen's; Keep clear stays as the server has it, set from the terminal meanwhile.
        static void ApplyLists(ConnectorBlock connector, string lists)
        {
            var keepsClear = connector.Setup.KeepsClear;
            connector.Setup.Read(lists);
            connector.Setup.KeepsClear = keepsClear;
        }

        /// <summary>Sends the Keep clear setting of <paramref name="connector" />, just set on this machine, to where it counts.</summary>
        public void ShareKeepClear(ConnectorBlock connector)
        {
            var change = KeepClear(connector);
            if (_isServer)
                SendToAll(change);
            else
                _channel.SendToServer(change, true);
        }

        static SetupChange Change(ConnectorBlock connector) => new SetupChange { Connector = connector.Block.EntityId, Setup = connector.Setup.Write() };

        // On the server, a connector found has its storage read first, so the setup told or changed is the saved one, never
        // the empty one it holds before its first update.
        ConnectorBlock Find(long entityId)
        {
            var connector = ConnectorBlock.Of(MyAPIGateway.Entities.GetEntityById(entityId) as IMyTerminalBlock);
            if (connector != null && _isServer)
                connector.ReadStorage();
            return connector;
        }

        void Changed(ushort channelId, SetupChange change, ulong sender, bool fromServer)
        {
            // A message cut short reads no setup: it is dropped rather than taken as an empty one.
            var connector = Find(change.Connector);
            if (connector == null || change.Setup == null)
                return;
            if (!_isServer)
            {
                if (!fromServer)
                    return;
                // The storage first, marked read, so the block's first update never lays its older copy over the server's.
                connector.ReadStorage();
                connector.Setup.Read(change.Setup);
                KeepClearShown?.Invoke();
                return;
            }

            // Lists come only from the player holding the screen, with access, and no larger than any real setup.
            // Refused, a player with access or holding the screen is told the setup as it stands, so their copy goes back to
            // it; anyone else is not answered, so no message without access costs the server a whole setup. A setup saved by a
            // newer version is kept word for word, and no list from this one replaces it.
            var holds = _holds.IsHeldBy(change.Connector, sender);
            if (!MayChange(connector, sender) || !holds || ConnectorSetup.SizeOf(change.Setup) > ConnectorSetup.LongestDraft || connector.Setup.IsUnreadable)
            {
                if (holds || MayChange(connector, sender))
                    SendSetup(connector, sender);
                return;
            }

            // A setup this version cannot read comes only from storage, kept from a newer version; from a player it is refused,
            // or it would lock the connector against every later edit.
            var sent = new ConnectorSetup();
            sent.Read(change.Setup);
            if (sent.IsUnreadable)
            {
                SendSetup(connector, sender);
                return;
            }

            ApplyLists(connector, change.Setup);
            SendSetupToAll(connector);
        }

        void KeepClearChanged(ushort channelId, KeepClearChange change, ulong sender, bool fromServer)
        {
            var connector = Find(change.Connector);
            if (connector == null)
                return;
            if (!_isServer)
            {
                if (!fromServer)
                    return;
                // The storage first, marked read, so the block's first update never lays its older copy over the server's.
                connector.ReadStorage();
                connector.Setup.KeepsClear = change.On != 0;
                KeepClearShown?.Invoke();
                return;
            }

            // Refused, the sender is told the setting as it stands, so their checkbox goes back to the server's: it is a few
            // bytes, and no secret.
            if (!MayChange(connector, sender) || connector.Setup.IsUnreadable)
            {
                _channel.Send(KeepClear(connector), sender, true);
                return;
            }

            connector.Setup.KeepsClear = change.On != 0;
            SendToAll(KeepClear(connector));
            // A host is a player too: its open terminal shows the change.
            KeepClearShown?.Invoke();
        }

        // Only a setup that fits a message travels: one kept word for word from a newer version may be any size, and is left
        // to the grid's storage, which carries it.
        void SendSetup(ConnectorBlock connector, ulong player)
        {
            var change = Change(connector);
            if (ConnectorSetup.SizeOf(change.Setup) <= ConnectorSetup.LongestSize)
                _channel.Send(change, player, true);
        }

        void SendSetupToAll(ConnectorBlock connector)
        {
            var change = Change(connector);
            if (ConnectorSetup.SizeOf(change.Setup) <= ConnectorSetup.LongestSize)
                SendToAll(change);
        }

        static KeepClearChange KeepClear(ConnectorBlock connector) =>
            new KeepClearChange { Connector = connector.Block.EntityId, On = connector.Setup.KeepsClear ? 1 : 0 };

        // Every player, the sender included, so a relay built before the sender's own change reached the server is followed by
        // the server's result and never leaves the sender out of step; not the server itself, which holds it. A setup is no
        // secret, as the grid's storage carries it to every machine anyway, and a player given access later has it current.
        void SendToAll<T>(T message) where T : struct
        {
            _players.Clear();
            MyAPIGateway.Players.GetPlayers(_players);
            var self = MyAPIGateway.Multiplayer.MyId;
            foreach (var player in _players)
            {
                if (player.SteamUserId != self && !player.IsBot)
                    _channel.Send(message, player.SteamUserId, true);
            }
        }

        static bool MayChange(ConnectorBlock connector, ulong player)
        {
            var identity = MyAPIGateway.Players.TryGetIdentityId(player);
            return identity != 0 && connector.Block.HasPlayerAccess(identity);
        }
    }
}
