using System;
using System.Collections.Generic;
using Mal.MdkModMixin.Network;
using Sandbox.Game;
using Sandbox.ModAPI;

namespace SprocketConnector.Setup
{
    /// <summary>Lets one player at a time have a connector's setup screen open: while one has it open, no other can open it.</summary>
    /// <remarks>The server keeps who has which open; a player asks it before opening, and lets go on closing or leaving the game.</remarks>
    public class SetupHolds
    {
        /// <summary>How long an answer from the server is waited for before an ask is sent again, and before a late answer opens no screen.</summary>
        public static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(5);

        readonly NetworkChannel _channel;
        readonly bool _isServer;
        readonly Dictionary<long, ulong> _holders = new Dictionary<long, ulong>();    // on the server: connector id to the player who has its screen open
        readonly Dictionary<long, Action<bool>> _waiting = new Dictionary<long, Action<bool>>();    // on a player's machine: answers awaited, by connector id
        readonly Dictionary<long, TimeSpan> _asked = new Dictionary<long, TimeSpan>();    // on a player's machine: when each awaited answer was asked for, in play time
        readonly Dictionary<long, int> _askNumbers = new Dictionary<long, int>();    // on a player's machine: the number of the latest ask sent, by connector id
        int _lastAsk;
        readonly Dictionary<long, ulong> _identities = new Dictionary<long, ulong>();    // on the server: each holder's identity to their steam id, as a disconnect names only the identity
        readonly List<long> _released = new List<long>();
        readonly Func<long, bool> _isOpenHere;

        /// <summary>On the server, sends a player let open a connector's screen what it shows, by connector id and steam id, before the answer is sent; returns false where it cannot, and the screen stays shut.</summary>
        public Func<long, ulong, bool> Opening { get; set; }

        /// <summary>Raised on the server as a hold ends, by connector id: let go, dropped with its block, or its player gone.</summary>
        public event Action<long> Ended;

        /// <summary>On the server, returns true where another connector sharing the connector's setup has its screen open to a player other than the one asking, by connector id and steam id.</summary>
        public Func<long, ulong, bool> IsHeldBeside { get; set; }

        /// <summary>Returns true if the screen of <paramref name="connector" /> is open to a player other than <paramref name="player" />, by steam id.</summary>
        /// <remarks>Answered on the server only, which keeps the holds.</remarks>
        public bool IsHeldByOther(long connector, ulong player)
        {
            ulong holder;
            return _holders.TryGetValue(connector, out holder) && holder != player;
        }

        /// <summary>
        ///     Initializes the holds on <paramref name="channel" />, which must carry the types <see cref="Carry" /> adds;
        ///     <paramref name="isOpenHere" /> says whether a connector's screen is open on this machine, by connector id.
        /// </summary>
        public SetupHolds(NetworkChannel channel, Func<long, bool> isOpenHere)
        {
            _channel = channel;
            _isOpenHere = isOpenHere;
            _isServer = NetworkChannel.Network.IsServer;
            _channel.ListenFor<SetupHold>(Heard);
            if (_isServer)
                MyVisualScriptLogicProvider.PlayerDisconnected += OnDisconnected;
        }

        /// <summary>Adds the message type the holds send to <paramref name="builder" />.</summary>
        public static NetworkChannel.Builder Carry(NetworkChannel.Builder builder) =>
            builder.UsingModel<SetupHold>(SetupHold.SizeOf, SetupHold.Read, SetupHold.Write);

        /// <summary>Stops listening.</summary>
        public void Close()
        {
            _channel.StopListeningFor<SetupHold>(Heard);
            if (_isServer)
                MyVisualScriptLogicProvider.PlayerDisconnected -= OnDisconnected;
        }

        /// <summary>Asks to open the setup screen of <paramref name="connector" />; <paramref name="answered" /> runs with whether it may.</summary>
        /// <remarks>On the server the answer comes at once; elsewhere it comes when the server's reply arrives.</remarks>
        public void Ask(long connector, Action<bool> answered)
        {
            if (_isServer)
            {
                // Raised for the server's own player too, as for any other, so what the screen was shown is noted on every grant.
                var self = MyAPIGateway.Multiplayer.MyId;
                var opens = Take(connector, self, MyAPIGateway.Session.Player?.IdentityId ?? 0);
                if (opens && Opening != null && !Opening(connector, self))
                {
                    Let(connector, self);
                    opens = false;
                }

                answered(opens);
                return;
            }

            // One ask at a time per connector: a press while one is on its way takes its answer, so two answers never meet
            // one window. An ask long unanswered is sent again, so an answer lost on the way never leaves the button dead.
            var now = MyAPIGateway.Session.ElapsedPlayTime;
            DropStale(now);
            _waiting[connector] = answered;
            TimeSpan asked;
            if (_asked.TryGetValue(connector, out asked) && now - asked < LongestWait)
                return;
            _asked[connector] = now;
            _askNumbers[connector] = ++_lastAsk;
            _channel.SendToServer(new SetupHold { Connector = connector, Says = SetupHoldSays.Open, Ask = _lastAsk }, true);
        }

        // An ask unanswered past the wait has had its answer lost, or will find a player who has given up: it is forgotten.
        void DropStale(TimeSpan now)
        {
            _released.Clear();
            foreach (var ask in _asked)
            {
                if (now - ask.Value >= LongestWait)
                    _released.Add(ask.Key);
            }

            foreach (var connector in _released)
            {
                _asked.Remove(connector);
                _askNumbers.Remove(connector);
                _waiting.Remove(connector);
            }
        }

        /// <summary>Lets go of the setup screen of <paramref name="connector" />, closed on this machine.</summary>
        public void Release(long connector)
        {
            if (_isServer)
                Let(connector, MyAPIGateway.Multiplayer.MyId);
            else
                _channel.SendToServer(new SetupHold { Connector = connector, Says = SetupHoldSays.Close }, true);
        }

        /// <summary>Drops the hold on the setup screen of <paramref name="connector" />, whose block is closing.</summary>
        /// <remarks>On the server it lets go of the hold; on a player's machine it forgets an ask still waiting for an answer.</remarks>
        public void Drop(long connector)
        {
            // On a player's machine, an ask still waiting for this connector is forgotten with it.
            _waiting.Remove(connector);
            _asked.Remove(connector);
            _askNumbers.Remove(connector);
            ulong holder;
            if (!_isServer || !_holders.TryGetValue(connector, out holder))
                return;
            _holders.Remove(connector);
            Forget(holder);
            Ended?.Invoke(connector);
        }

        /// <summary>Returns true if <paramref name="player" />, by steam id, has the setup screen of <paramref name="connector" /> open.</summary>
        /// <remarks>Answered on the server only, which keeps the holds.</remarks>
        public bool IsHeldBy(long connector, ulong player)
        {
            ulong holder;
            return _holders.TryGetValue(connector, out holder) && holder == player;
        }

        void Heard(ushort channelId, SetupHold hold, ulong sender, bool fromServer)
        {
            if (hold.Connector == 0)
                return;
            if (_isServer)
            {
                if (hold.Says == SetupHoldSays.Open)
                {
                    var opens = Take(hold.Connector, sender, MyAPIGateway.Players.TryGetIdentityId(sender));
                    if (opens && Opening != null && !Opening(hold.Connector, sender))
                    {
                        Let(hold.Connector, sender);
                        opens = false;
                    }

                    _channel.Send(new SetupHold { Connector = hold.Connector, Says = opens ? SetupHoldSays.Yes : SetupHoldSays.No, Ask = hold.Ask }, sender, true);
                }
                else if (hold.Says == SetupHoldSays.Close)
                    Let(hold.Connector, sender);
                return;
            }

            Action<bool> answered;
            if (!fromServer)
                return;
            // Only the answer to the latest ask is taken: one to an earlier ask, late, says nothing of the screen now.
            int latest;
            var current = _askNumbers.TryGetValue(hold.Connector, out latest) && latest == hold.Ask;
            if (current)
            {
                _asked.Remove(hold.Connector);
                _askNumbers.Remove(hold.Connector);
            }

            if (!current || !_waiting.TryGetValue(hold.Connector, out answered))
            {
                // A yes nobody waits for, as when an earlier answer to an ask sent twice was taken first: handed straight back,
                // or the server would keep the screen as this player's with no window open and lock everyone out; but not while
                // a window is open here, which that earlier answer opened, and which the hold belongs to.
                // Nor while a newer ask is on its way: the server takes that one as this player's too, and its answer settles
                // the hold, where a close sent now could reach the server after it and take the hold from the window it opens.
                if (hold.Says == SetupHoldSays.Yes && !_isOpenHere(hold.Connector) && !_askNumbers.ContainsKey(hold.Connector))
                    Release(hold.Connector);
                return;
            }

            _waiting.Remove(hold.Connector);
            answered(hold.Says == SetupHoldSays.Yes);
        }

        // Whether the player may open the screen: no while another has it open. A player asking again for a screen they have
        // open already may: their earlier window may have been lost unclosed. A connector gone, or one the player has no
        // access to, is a no too: a no is a no, and the player is told the screen is in use (Mal: "if someone else has opened
        // the dialog, another player can't. Simple as that."). Without access the terminal is out of reach anyway, and a
        // connector gone closes its terminal with it.
        // The identity comes from the caller: the server's own player by the session, which needs no steam id to find it.
        bool Take(long connector, ulong player, long identity)
        {
            var block = MyAPIGateway.Entities.GetEntityById(connector) as IMyTerminalBlock;
            if (block == null || block.MarkedForClose)
            {
                Drop(connector);
                return false;
            }

            ulong holder;
            if (identity == 0 || !block.HasPlayerAccess(identity) || _holders.TryGetValue(connector, out holder) && holder != player
                || (IsHeldBeside?.Invoke(connector, player) ?? false))
                return false;
            _holders[connector] = player;
            _identities[identity] = player;
            return true;
        }

        void Let(long connector, ulong player)
        {
            ulong holder;
            if (!_holders.TryGetValue(connector, out holder) || holder != player)
                return;
            _holders.Remove(connector);
            Forget(player);
            Ended?.Invoke(connector);
        }

        // A player holding nothing more needs no entry for their disconnect.
        void Forget(ulong player)
        {
            if (_holders.ContainsValue(player))
                return;
            // Found by steam id: the game may have dropped the player from its list, and could not give the identity.
            _released.Clear();
            foreach (var known in _identities)
            {
                if (known.Value == player)
                    _released.Add(known.Key);
            }

            foreach (var identity in _released)
                _identities.Remove(identity);
        }

        // The player may be gone from the game's list by the time it says so: their steam id is taken from the holds first.
        void OnDisconnected(long identity)
        {
            ulong player;
            if (!_identities.TryGetValue(identity, out player))
                player = MyAPIGateway.Multiplayer.Players.TryGetSteamId(identity);
            _identities.Remove(identity);
            if (player == 0)
                return;
            _released.Clear();
            foreach (var hold in _holders)
            {
                if (hold.Value == player)
                    _released.Add(hold.Key);
            }

            foreach (var connector in _released)
            {
                _holders.Remove(connector);
                Ended?.Invoke(connector);
            }
        }
    }
}
