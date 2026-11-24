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
        readonly Dictionary<long, List<string>> _shown = new Dictionary<long, List<string>>();    // on the server: each setup as its open screen was shown it, once a grant
        readonly HashSet<ConnectorBlock> _counted = new HashSet<ConnectorBlock>();    // on the server: setups whose totals counted down since last told
        readonly List<ConnectorBlock> _telling = new List<ConnectorBlock>();
        int _ticks;

        // How often counted-down totals are told to the players, in ticks: often enough to look live in a terminal, never a
        // message a transfer.
        const int CountedTicks = 60;

        // How many setups shown within one hold are kept, as asks answered again under lag show it more than once.
        const int MostShown = 4;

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
            _channel.ListenFor<SwitchChange>(SwitchChanged);
            if (_isServer)
            {
                // Letting a player open the screen sends them the setup as the server holds it first, so the draft is never made from an old copy.
                // The totals it shows are noted, so those the player leaves alone keep what the server counts down meanwhile.
                _holds.Opening += (connector, player) =>
                {
                    var block = Find(connector);
                    if (block == null)
                        return;
                    // Only a setup the screen is shown is noted: one too large to send leaves the player's draft made from
                    // their own copy, whose totals the server cannot tell from edits, and the screen's lists are then taken as sent.
                    // An ask answered again within one hold, as under lag, adds to what was shown: the window was made from one of them.
                    List<string> shown;
                    // Not sent again, the window keeps what it was made from: what was noted stays, and nothing is added. Not
                    // sent the first time, nothing is noted, and the screen's lists are taken as sent.
                    if (player != MyAPIGateway.Multiplayer.MyId && !SendSetup(block, player))
                        return;
                    if (_shown.TryGetValue(connector, out shown))
                    {
                        // A setup shown again unchanged adds nothing; and only the latest few are kept, so a client asking
                        // over and over costs the server no more than they are.
                        var text = block.Setup.Write();
                        if (shown[shown.Count - 1] != text)
                            shown.Add(text);
                        if (shown.Count > MostShown)
                            shown.RemoveAt(0);
                    }
                    else
                        _shown[connector] = new List<string> { block.Setup.Write() };
                };
                _holds.Ended += connector => _shown.Remove(connector);
            }
        }

        /// <summary>Raised as a setup or switch from elsewhere is applied on this machine, so an open terminal shows its switches.</summary>
        public event Action SwitchesShown;

        /// <summary>Raised on the server as a connector's setup or switches change, so work planned from them is planned again.</summary>
        public event Action<ConnectorBlock> SetupChanged;

        /// <summary>Adds the message types the sync sends to <paramref name="builder" />.</summary>
        public static NetworkChannel.Builder Carry(NetworkChannel.Builder builder)
        {
            return builder
                .UsingModel<SetupChange>(SetupChange.SizeOf, SetupChange.Read, SetupChange.Write)
                .UsingModel<SwitchChange>(SwitchChange.SizeOf, SwitchChange.Read, SwitchChange.Write);
        }

        /// <summary>Stops listening.</summary>
        public void Close()
        {
            _channel.StopListeningFor<SetupChange>(Changed);
            _channel.StopListeningFor<SwitchChange>(SwitchChanged);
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

        // The lists are the screen's; the switches stay as the server has them, set from the terminal meanwhile, and so do the
        // totals the player left as the screen showed them, counted down meanwhile.
        void ApplyLists(ConnectorBlock connector, string lists)
        {
            var sent = new ConnectorSetup();
            sent.Read(lists);
            List<string> shownTexts;
            if (_shown.TryGetValue(connector.Block.EntityId, out shownTexts))
            {
                _shown.Remove(connector.Block.EntityId);
                var shown = new List<ConnectorSetup>();
                foreach (var text in shownTexts)
                {
                    var setup = new ConnectorSetup();
                    setup.Read(text);
                    shown.Add(setup);
                }

                sent.KeepCounted(shown, connector.Setup);
            }

            sent.KeepsClear = connector.Setup.KeepsClear;
            sent.IsAutomatic = connector.Setup.IsAutomatic;
            connector.Setup.Read(sent.Write());
            SetupChanged?.Invoke(connector);
        }

        /// <summary>Notes that <paramref name="connector" />'s totals were counted down on the server, to be told to every player soon.</summary>
        /// <remarks>Told at most once a second by <see cref="Update" />: a move counts down on every transfer.</remarks>
        public void Counted(ConnectorBlock connector) => _counted.Add(connector);

        /// <summary>Tells the players the totals counted down lately, once a second; call every tick on the server.</summary>
        public void Update()
        {
            if (_ticks < CountedTicks)
                _ticks++;
            if (_ticks < CountedTicks || _counted.Count == 0)
                return;
            _ticks = 0;
            _telling.AddRange(_counted);
            _counted.Clear();
            foreach (var connector in _telling)
            {
                if (!connector.Block.MarkedForClose)
                    SendSetupToAll(connector);
            }

            _telling.Clear();
            // A host is a player too: its open terminal shows the change.
            SwitchesShown?.Invoke();
        }

        /// <summary>Sends the switch <paramref name="which" /> of <paramref name="connector" />, just set on this machine, to where it counts.</summary>
        public void ShareSwitch(ConnectorBlock connector, SetupSwitch which)
        {
            var change = Switch(connector, which);
            if (_isServer)
            {
                SetupChanged?.Invoke(connector);
                SendToAll(change);
            }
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
                SwitchesShown?.Invoke();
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

        void SwitchChanged(ushort channelId, SwitchChange change, ulong sender, bool fromServer)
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
                connector.Setup.Set(change.Switch, change.On != 0);
                SwitchesShown?.Invoke();
                return;
            }

            // Refused, the sender is told the setting as it stands, so their checkbox goes back to the server's: it is a few
            // bytes, and no secret.
            if (!MayChange(connector, sender) || connector.Setup.IsUnreadable)
            {
                _channel.Send(Switch(connector, change.Switch), sender, true);
                return;
            }

            connector.Setup.Set(change.Switch, change.On != 0);
            SetupChanged?.Invoke(connector);
            SendToAll(Switch(connector, change.Switch));
            // A host is a player too: its open terminal shows the change.
            SwitchesShown?.Invoke();
        }

        // Only a setup that fits a message travels: one kept word for word from a newer version may be any size, and is left
        // to the grid's storage, which carries it.
        // Returns whether it was sent.
        bool SendSetup(ConnectorBlock connector, ulong player)
        {
            var change = Change(connector);
            if (ConnectorSetup.SizeOf(change.Setup) > ConnectorSetup.LongestSize)
                return false;
            _channel.Send(change, player, true);
            return true;
        }

        void SendSetupToAll(ConnectorBlock connector)
        {
            var change = Change(connector);
            if (ConnectorSetup.SizeOf(change.Setup) <= ConnectorSetup.LongestSize)
                SendToAll(change);
        }

        static SwitchChange Switch(ConnectorBlock connector, SetupSwitch which) =>
            new SwitchChange { Connector = connector.Block.EntityId, Switch = which, On = connector.Setup.Get(which) ? 1 : 0 };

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

        static bool MayChange(ConnectorBlock connector, ulong player) => Access.MayUse(connector.Block, player);
    }
}
