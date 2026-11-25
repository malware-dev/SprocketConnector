using System;
using System.Collections.Generic;
using Mal.MdkModMixin.Network;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace SprocketConnector.Setup
{
    /// <summary>Keeps every machine's copy of the connectors' storage the same as the server's, and carries setup screens' edits to the server.</summary>
    /// <remarks>
    ///     The server holds the setups that count: it sorts the connectors into groups and moves items. The lists change only
    ///     from the player holding a connector's setup screen, as it closes; the switches change from the terminal, on their
    ///     own. Only players with access to a connector change it. Every player is told each connector as it stores itself,
    ///     group, switches and, on a group's hero, the lists, so a blueprint made on any machine keeps them; a player joining has
    ///     it from the grid's storage. The player opening a screen is sent what it shows first: the group's lists and the
    ///     names of the construct's other groups; another group's lists are sent as the screen names it, and the group is then
    ///     held for that player too. Lists sent back are kept only for a group whose lists the player was shown.
    /// </remarks>
    public class SetupSync
    {
        readonly NetworkChannel _channel;
        readonly SetupHolds _holds;
        readonly SetupGroups _groups;
        readonly bool _isServer;
        readonly List<IMyPlayer> _players = new List<IMyPlayer>();
        readonly Dictionary<long, List<GroupView>> _shown = new Dictionary<long, List<GroupView>>();    // on the server: each group an open screen was shown with its lists
        readonly Dictionary<long, SetupGroup> _joined = new Dictionary<long, SetupGroup>();    // on the server: the group an open screen last looked up, held for its player
        readonly HashSet<ConnectorBlock> _toTell = new HashSet<ConnectorBlock>();    // on the server: connectors whose storage changed since last told
        readonly HashSet<ConnectorBlock> _counted = new HashSet<ConnectorBlock>();    // on the server: connectors whose group's totals counted down since last told
        readonly List<ConnectorBlock> _telling = new List<ConnectorBlock>();
        readonly List<SetupGroup> _beside = new List<SetupGroup>();
        int _ticks;

        // How often counted-down totals are told to the players, in ticks: never a message a transfer.
        const int CountedTicks = 60;

        // How many groups shown within one hold are kept, as asks answered again under lag show one more than once.
        const int MostShown = 16;

        /// <summary>
        ///     Initializes the sync on <paramref name="channel" />, which must carry the types <see cref="Carry" /> adds; list
        ///     changes are taken only from the player <paramref name="holds" /> says holds the screen, into <paramref name="groups" />,
        ///     the server's setup groups, null elsewhere.
        /// </summary>
        public SetupSync(NetworkChannel channel, SetupHolds holds, SetupGroups groups)
        {
            _channel = channel;
            _holds = holds;
            _groups = groups;
            _isServer = NetworkChannel.Network.IsServer;
            _channel.ListenFor<SetupChange>(Changed);
            _channel.ListenFor<SwitchChange>(SwitchChanged);
            _channel.ListenFor<ViewChange>(ViewChanged);
            _channel.ListenFor<GroupLookup>(LookedUpHere);
            if (!_isServer)
                return;
            _holds.IsHeldBeside = IsHeldBeside;
            // Letting a player open the screen sends them what it shows first, so the draft is never made from an old copy. The
            // lists it shows are noted, so those the player leaves alone keep what the server counts down meanwhile.
            _holds.Opening = (connector, player) =>
            {
                var block = Find(connector);
                if (block == null)
                    return false;
                var view = ViewOf(block);
                if (player == MyAPIGateway.Multiplayer.MyId)
                    block.View = view;
                else if (!SendView(block, view, player))
                    return false;
                Shown(connector, view.Find(view.Group));
                return true;
            };
            _holds.Ended += connector =>
            {
                _shown.Remove(connector);
                _joined.Remove(connector);
            };
        }

        /// <summary>Raised as a connector's storage or switches from elsewhere are applied on this machine, so an open terminal shows its switches.</summary>
        public event Action SwitchesShown;

        /// <summary>Raised on this machine as the server answers a <see cref="Look" />, or refuses lists sent from this machine's screen.</summary>
        public event Action<GroupLookup> LookedUp;

        /// <summary>Raised on the server as a connector's setup, group or switches change, so work planned from them is planned again.</summary>
        public event Action<ConnectorBlock> SetupChanged;

        /// <summary>Adds the message types the sync sends to <paramref name="builder" />.</summary>
        public static NetworkChannel.Builder Carry(NetworkChannel.Builder builder)
        {
            return builder
                .UsingModel<SetupChange>(SetupChange.SizeOf, SetupChange.Read, SetupChange.Write)
                .UsingModel<SwitchChange>(SwitchChange.SizeOf, SwitchChange.Read, SwitchChange.Write)
                .UsingModel<ViewChange>(ViewChange.SizeOf, ViewChange.Read, ViewChange.Write)
                .UsingModel<GroupLookup>(GroupLookup.SizeOf, GroupLookup.Read, GroupLookup.Write);
        }

        /// <summary>Stops listening.</summary>
        public void Close()
        {
            _channel.StopListeningFor<SetupChange>(Changed);
            _channel.StopListeningFor<SwitchChange>(SwitchChanged);
            _channel.StopListeningFor<ViewChange>(ViewChanged);
            _channel.StopListeningFor<GroupLookup>(LookedUpHere);
        }

        /// <summary>Asks the server for the setup group named <paramref name="name" /> on <paramref name="connector" />'s construct, for its open screen; the answer raises <see cref="LookedUp" />.</summary>
        public void Look(ConnectorBlock connector, string name)
        {
            var ask = new GroupLookup { Connector = connector.Block.EntityId, Group = name, Says = GroupLookupSays.Ask };
            if (!_isServer)
            {
                _channel.SendToServer(ask, true);
                return;
            }

            var answer = Answer(ask, MyAPIGateway.Multiplayer.MyId);
            if (answer.Connector != 0)
                LookedUp?.Invoke(answer);
        }

        /// <summary>Sends <paramref name="edited" />, a setup just edited on this machine's setup screen, packed: the group the connector is to be in, and its lists, or none where the group's are kept.</summary>
        /// <remarks>
        ///     Called before the screen's hold is let go, which the server needs to take it. A player's machine applies nothing
        ///     itself: it takes the connector as the server tells it back, so a refusal never leaves it out of step.
        /// </remarks>
        public void ShareLists(ConnectorBlock connector, string edited)
        {
            if (!_isServer)
            {
                _channel.SendToServer(new SetupChange { Connector = connector.Block.EntityId, Setup = edited }, true);
                return;
            }

            Apply(connector, edited, MyAPIGateway.Multiplayer.MyId);
        }

        /// <summary>Notes that <paramref name="connector" />'s storage changed on the server, to be told to every player on the next tick.</summary>
        public void Tell(ConnectorBlock connector)
        {
            if (_isServer)
                _toTell.Add(connector);
        }

        /// <summary>Notes that <paramref name="connector" />'s group's totals were counted down on the server, to be told to every player soon.</summary>
        /// <remarks>Told at most once a second by <see cref="Update" />: a move counts down on every transfer.</remarks>
        public void Counted(ConnectorBlock connector) => _counted.Add(connector);

        /// <summary>Tells the players what changed on the server: storage on the next tick, counted totals once a second; call every tick on the server.</summary>
        public void Update()
        {
            if (_ticks < CountedTicks)
                _ticks++;
            if (_ticks >= CountedTicks && _counted.Count > 0)
            {
                _ticks = 0;
                foreach (var connector in _counted)
                    _toTell.Add(connector.Group?.Hero ?? connector);
                _counted.Clear();
            }

            if (_toTell.Count == 0)
                return;
            _telling.AddRange(_toTell);
            _toTell.Clear();
            foreach (var connector in _telling)
            {
                if (!connector.Block.MarkedForClose)
                    SendToAll(Change(connector));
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

        // On the server: the group the edit names, joined or made, with the edit's lists, kept only where the player was shown
        // that group's lists, or the group is new; the totals the player left as shown keep what the server counted down meanwhile.
        void Apply(ConnectorBlock connector, string edited, ulong player)
        {
            var sent = GameBinary.Unpack<StoredSetup>(edited);
            if (sent == null)
                return;
            var name = GroupNames.Clean(sent.Group);
            var lists = new ConnectorSetup();
            lists.Load(sent);
            var id = connector.Block.EntityId;
            List<GroupView> views;
            _shown.TryGetValue(id, out views);
            _shown.Remove(id);
            // A new group's draft started from the lists of the connector's own group.
            var target = _groups.Find(connector, name);
            var shownName = target == null ? connector.GroupName : name;
            var shown = new List<ConnectorSetup>();
            if (views != null)
            {
                foreach (var view in views)
                {
                    if (view.Lists == null || !GroupNames.AreSame(view.Name, shownName))
                        continue;
                    var setup = new ConnectorSetup();
                    setup.Load(view.Lists);
                    shown.Add(setup);
                }
            }

            // Lists for a group the player never saw would replace lists they never saw: refused, and the player told.
            if (target != null && shown.Count == 0)
            {
                Refuse(connector, player);
                return;
            }

            if (shown.Count > 0)
                lists.KeepCounted(shown, target?.Setup ?? connector.Setup);
            var old = connector.Group;
            var group = _groups.Move(connector, name, lists);
            group.Setup.Load(lists.ToStored());
            group.HasLists = true;
            foreach (var member in group.Members)
                Tell(member);
            if (old != null && old != group)
            {
                foreach (var member in old.Members)
                    Tell(member);
            }

            Tell(connector);
            SetupChanged?.Invoke(connector);
        }

        // On the server: tells player the lists their screen sent were not kept, and the connector as it stands.
        void Refuse(ConnectorBlock connector, ulong player)
        {
            var refused = new GroupLookup { Connector = connector.Block.EntityId, Says = GroupLookupSays.Refused };
            if (player == MyAPIGateway.Multiplayer.MyId)
            {
                LookedUp?.Invoke(refused);
                return;
            }

            _channel.Send(refused, player, true);
            _channel.Send(Change(connector), player, true);
        }

        // Notes that the screen of connector was shown group with its lists.
        void Shown(long connector, GroupView group)
        {
            if (group?.Lists == null)
                return;
            List<GroupView> shown;
            if (!_shown.TryGetValue(connector, out shown))
                _shown[connector] = shown = new List<GroupView>();
            // Only the latest few are kept, so a client asking over and over costs the server no more than they are.
            shown.Add(group);
            if (shown.Count > MostShown)
                shown.RemoveAt(0);
        }

        // On the server: the answer to ask from player, who must hold the asking connector's screen; no connector where none is due.
        GroupLookup Answer(GroupLookup ask, ulong player)
        {
            var connector = Find(ask.Connector);
            if (connector == null || !_holds.IsHeldBy(ask.Connector, player))
                return new GroupLookup();
            var name = GroupNames.Clean(ask.Group);
            var answer = new GroupLookup { Connector = ask.Connector, Group = name };
            var group = _groups.Find(connector, name);
            // Whatever the answer, a group looked up before is let go: the screen names this one now.
            _joined.Remove(ask.Connector);
            if (group == null)
            {
                answer.Says = GroupLookupSays.New;
                return answer;
            }

            if (IsHeldByOther(group, player))
            {
                answer.Says = GroupLookupSays.Held;
                return answer;
            }

            var view = new GroupView { Name = group.Name, Lists = group.Setup.ToStored(), Members = group.Members.Count };
            answer.View = GameBinary.Pack(view);
            if (ConnectorSetup.SizeOf(answer.View) > ConnectorSetup.LongestSize)
            {
                answer.Says = GroupLookupSays.TooLarge;
                answer.View = null;
                return answer;
            }

            answer.Says = GroupLookupSays.Shown;
            // The connector's own group is held by its screen already.
            if (group != connector.Group)
                _joined[ask.Connector] = group;
            Shown(ask.Connector, view);
            return answer;
        }

        // What the screen of connector shows: its group's lists, and the names of the construct's other groups.
        SetupView ViewOf(ConnectorBlock connector)
        {
            _groups.GroupsBeside(connector, _beside);
            var view = new SetupView { Group = connector.GroupName, Groups = new List<GroupView>(), Construct = connector.Group?.ConstructName ?? "" };
            foreach (var group in _beside)
                view.Groups.Add(new GroupView
                {
                    Name = group.Name,
                    Lists = GroupNames.AreSame(group.Name, connector.GroupName) ? group.Setup.ToStored() : null,
                    Members = group.Members.Count
                });
            if (view.Find(connector.GroupName) == null)
                view.Groups.Add(new GroupView { Name = connector.GroupName, Lists = connector.Setup.ToStored(), Members = 1 });
            _beside.Clear();
            return view;
        }

        // Sends view to player, the other groups left out where the whole is too large, as they can still be named; returns
        // whether it was sent.
        bool SendView(ConnectorBlock connector, SetupView view, ulong player)
        {
            var change = new ViewChange { Connector = connector.Block.EntityId, View = GameBinary.Pack(view) };
            if (ConnectorSetup.SizeOf(change.View) > ConnectorSetup.LongestSize)
            {
                view.Groups.RemoveAll(group => !GroupNames.AreSame(group.Name, view.Group));
                change.View = GameBinary.Pack(view);
                if (ConnectorSetup.SizeOf(change.View) > ConnectorSetup.LongestSize)
                    return false;
            }

            _channel.Send(change, player, true);
            return true;
        }

        // Whether another connector of the same group as connector has its screen open to a player other than player, or
        // another player's screen has looked the group up.
        bool IsHeldBeside(long connector, ulong player)
        {
            var group = Find(connector)?.Group;
            return group != null && IsHeldByOther(group, player);
        }

        // Whether group's setup is open to a player other than player: on one of its connectors, or looked up from another.
        bool IsHeldByOther(SetupGroup group, ulong player)
        {
            foreach (var member in group.Members)
            {
                if (_holds.IsHeldByOther(member.Block.EntityId, player))
                    return true;
            }

            foreach (var joined in _joined)
            {
                if (joined.Value == group && _holds.IsHeldByOther(joined.Key, player))
                    return true;
            }

            return false;
        }

        static SetupChange Change(ConnectorBlock connector) => new SetupChange { Connector = connector.Block.EntityId, Setup = GameBinary.Pack(connector.ToStored()) };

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
                var stored = GameBinary.Unpack<StoredSetup>(change.Setup);
                if (stored == null)
                    return;
                connector.Load(stored);
                SwitchesShown?.Invoke();
                return;
            }

            // Lists come only from the player holding the screen, with access, and no larger than any real setup. Refused, a
            // player with access or holding the screen is told the connector as it stands, so their copy stays the server's.
            var holds = _holds.IsHeldBy(change.Connector, sender);
            if (!MayChange(connector, sender) || !holds || ConnectorSetup.SizeOf(change.Setup) > ConnectorSetup.LongestDraft)
            {
                if (holds || MayChange(connector, sender))
                    _channel.Send(Change(connector), sender, true);
                return;
            }

            Apply(connector, change.Setup, sender);
        }

        void LookedUpHere(ushort channelId, GroupLookup lookup, ulong sender, bool fromServer)
        {
            if (lookup.Connector == 0)
                return;
            if (!_isServer)
            {
                if (fromServer)
                    LookedUp?.Invoke(lookup);
                return;
            }

            if (lookup.Says != GroupLookupSays.Ask)
                return;
            var answer = Answer(lookup, sender);
            if (answer.Connector != 0)
                _channel.Send(answer, sender, true);
        }

        void ViewChanged(ushort channelId, ViewChange change, ulong sender, bool fromServer)
        {
            if (_isServer || !fromServer || change.View == null)
                return;
            var connector = Find(change.Connector);
            if (connector != null)
                connector.View = GameBinary.Unpack<SetupView>(change.View);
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
                connector.Set(change.Switch, change.On != 0);
                SwitchesShown?.Invoke();
                return;
            }

            // Refused, the sender is told the setting as it stands, so their checkbox goes back to the server's: it is a few
            // bytes, and no secret.
            if (!MayChange(connector, sender))
            {
                _channel.Send(Switch(connector, change.Switch), sender, true);
                return;
            }

            connector.Set(change.Switch, change.On != 0);
            SetupChanged?.Invoke(connector);
            SendToAll(Switch(connector, change.Switch));
            // A host is a player too: its open terminal shows the change.
            SwitchesShown?.Invoke();
        }

        static SwitchChange Switch(ConnectorBlock connector, SetupSwitch which) =>
            new SwitchChange { Connector = connector.Block.EntityId, Switch = which, On = connector.Get(which) ? 1 : 0 };

        // Every player, the sender included, so a relay built before the sender's own change reached the server is followed by
        // the server's result and never leaves the sender out of step; not the server itself, which holds it. A setup is no
        // secret, as the grid's storage carries it to every machine anyway.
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
