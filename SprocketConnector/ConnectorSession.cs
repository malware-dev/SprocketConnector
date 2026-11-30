using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Lumel.Input;
using Lumel.Screens;
using Lumel.Text;
using Lumel.Windows;
using Mal.MdkModMixin.Network;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces.Terminal;
using SprocketConnector.Admin;
using SprocketConnector.Automation;
using SprocketConnector.Moving;
using SprocketConnector.Setup;
using SprocketConnector.SetupScreen;
using VRage.Game;
using VRage.Game.Components;
using VRage.ModAPI;
using VRage.Utils;

namespace SprocketConnector
{
    /// <summary>The mod's one session: it carries the connectors' setups between machines, adds the connector's terminal controls, and shows the setup screen.</summary>
    [MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
    public class ConnectorSession : MySessionComponentBase
    {
        /// <summary>The id of the connector's read-only property holding the docked construct's name.</summary>
        /// <remarks>Read by Sprocket's <c>docked ship</c> and by players' scripts: it never changes once released.</remarks>
        public const string DockedConstructProperty = "DockedConstruct";

        // The id of the terminal button that opens the setup screen; fixed once released, as players' scripts may name it.
        const string SetupButtonId = "ConnectorExchange_Setup";

        // The id of the terminal button that opens the admin window; fixed once released, as players' scripts may name it.
        const string AdminButtonId = "ConnectorExchange_Admin";

        // The ids of the terminal checkboxes; fixed once released, as players' scripts name them.
        const string KeepClearId = "ConnectorExchange_KeepClear";
        const string AutomaticId = "ConnectorExchange_Automatic";

        // Static because the game keeps a block type's terminal controls for the whole run, world after world: they are added
        // once, and reach whichever session is running through Instance.
        static bool _controlsAdded;
        static readonly List<IMyTerminalControlCheckbox> _switchControls = new List<IMyTerminalControlCheckbox>();

        NetworkChannel _channel;
        SetupHolds _holds;
        bool _unloading;
        readonly Dictionary<long, SetupWindow> _open = new Dictionary<long, SetupWindow>();    // connectors whose setup screen window is open on this machine, to their windows
        Workspace _workspace;
        ItemCatalog _catalog;

        /// <summary>The running session, or null outside a world.</summary>
        /// <remarks>Static because the game constructs block logic with nothing of the mod's, so blocks reach the session through this.</remarks>
        public static ConnectorSession Instance { get; private set; }

        /// <summary>Keeps the connectors' setups the same on every machine.</summary>
        public SetupSync Sync { get; private set; }

        /// <summary>The moves under way; on the server only, null elsewhere.</summary>
        public MoveJobs Jobs { get; private set; }

        /// <summary>The setup groups; on the server only, null elsewhere.</summary>
        public SetupGroups Groups { get; private set; }

        /// <summary>The connector's Push and Pull, pressed here or asked of the server.</summary>
        public MoveActions Actions => _actions;

        /// <summary>Tells every player which connectors are exchanging.</summary>
        public ExchangingSync Exchanging { get; private set; }

        MoveActions _actions;
        AdminDesk _admin;
        AdminWindow _adminWindow;    // open on this machine, or null
        SprocketSupport _sprocket;
        Carrier _carrier;    // on the server, once the world has had a move under way
        bool _carrierFailed;

        /// <inheritdoc />
        public override void LoadData()
        {
            Instance = this;
            _channel = AdminDesk.Carry(ExchangingSync.Carry(MoveActions.Carry(SetupHolds.Carry(SetupSync.Carry(NetworkChannel.Create(GetType())))))).Build();
            _holds = new SetupHolds(_channel, id => _open.ContainsKey(id));
            MovingSettings settings = null;
            if (NetworkChannel.Network.IsServer)
            {
                Groups = new SetupGroups();
                settings = new MovingSettings();
                settings.Load();
                Jobs = new MoveJobs(settings.MillisecondsPerTick);
            }

            _admin = new AdminDesk(_channel, Jobs, settings);

            Sync = new SetupSync(_channel, _holds, Groups);
            _actions = new MoveActions(_channel, Jobs);
            Exchanging = new ExchangingSync(_channel);
            _sprocket = new SprocketSupport(() => Instance);
            if (Jobs != null)
            {
                _sprocket.Watch(Jobs);
                Jobs.ExchangingChanged += Exchanging.Tell;
                Sync.SetupChanged += Jobs.SetupChanged;
                Jobs.Counted += Sync.Counted;
                // A connector sorted into another group moves by other lists, and stores itself, and its group's hero, anew.
                Groups.Changed += connector =>
                {
                    Jobs.SetupChanged(connector);
                    Sync.Tell(connector);
                    if (connector.Group?.Hero != null)
                        Sync.Tell(connector.Group.Hero);
                };
            }
            Sync.LookedUp += LookedUp;
            // The game redraws a terminal control only when told: a setting from the server tells it.
            Sync.SwitchesShown += () =>
            {
                foreach (var control in _switchControls)
                    control.UpdateVisual();
            };
            if (!MyAPIGateway.Utilities.IsDedicated)
                _workspace = new Workspace("SprocketConnector");
        }

        /// <inheritdoc />
        public override void BeforeStart()
        {
            // The moves under way as the world saved. Not in LoadData, where mod storage is not reliably there yet.
            if (Jobs != null)
            {
                // Guarded: a damaged carrier costs the saved moves only, not the rest of the start.
                try
                {
                    _carrier = Carrier.Find();
                    Jobs.Restore(_carrier?.Text);
                }
                catch (Exception failure)
                {
                    MyLog.Default.WriteLineAndConsole("SprocketConnector: the moves under way as the world saved could not be read: " + failure);
                }
            }

            // Texts first: the terminal controls below and every screen read them. Players' machines only, as a server says nothing.
            if (_workspace != null && MyAPIGateway.Session?.Config != null)
            {
                Texts.Load(TextsFolder, MyAPIGateway.Session.Config.Language);
                MoveActions.ShowNames();
                MyAPIGateway.Gui.GuiControlRemoved += OnScreenClosed;
            }
        }

        /// <summary>Adds the connector's terminal controls, once a game run, when the first connector is set up.</summary>
        /// <remarks>
        ///     Called from a connector's first update rather than at session start: the game makes a block type's own controls
        ///     when it makes the first block of the type, and controls added before then come before the game's, or upset them.
        /// </remarks>
        public void AddControls()
        {
            if (_controlsAdded)
                return;
            _controlsAdded = true;

            var property = MyAPIGateway.TerminalControls.CreateProperty<string, IMyShipConnector>(DockedConstructProperty);
            property.Getter = block => ConnectorBlock.Of(block)?.Docked?.Name ?? "";
            property.Setter = delegate { };
            MyAPIGateway.TerminalControls.AddControl<IMyShipConnector>(property);

            var button = MyAPIGateway.TerminalControls.CreateControl<IMyTerminalControlButton, IMyShipConnector>(SetupButtonId);
            button.Title = Texts.Id("SprocketConnector.Terminal.Setup");
            button.Tooltip = Texts.Id("SprocketConnector.Terminal.SetupTip");
            button.Visible = block => Instance?._workspace != null;
            button.Action = block => Instance?.OpenSetup(ReadyOf(block));
            MyAPIGateway.TerminalControls.AddControl<IMyShipConnector>(button);

            // Shown only to an admin with creative tools on; asked as the terminal draws, as the game raises nothing when
            // creative tools or a player's rank change. The server checks the rank again on every ask.
            var admin = MyAPIGateway.TerminalControls.CreateControl<IMyTerminalControlButton, IMyShipConnector>(AdminButtonId);
            admin.Title = Texts.Id("SprocketConnector.Terminal.Admin");
            admin.Tooltip = Texts.Id("SprocketConnector.Terminal.AdminTip");
            admin.Visible = block => Instance?._workspace != null && AdminDesk.IsAllowed;
            admin.Action = block => Instance?.OpenAdmin();
            MyAPIGateway.TerminalControls.AddControl<IMyShipConnector>(admin);

            AddSwitch(KeepClearId, SetupSwitch.KeepClear, "SprocketConnector.Terminal.KeepClear", "SprocketConnector.Terminal.KeepClearTip");
            AddSwitch(AutomaticId, SetupSwitch.Automatic, "SprocketConnector.Terminal.Automatic", "SprocketConnector.Terminal.AutomaticTip");
            MoveActions.AddActions(() => Instance?._actions);
        }

        static void AddSwitch(string id, SetupSwitch which, string title, string tip)
        {
            var control = MyAPIGateway.TerminalControls.CreateControl<IMyTerminalControlCheckbox, IMyShipConnector>(id);
            _switchControls.Add(control);
            control.Title = Texts.Id(title);
            control.Tooltip = Texts.Id(tip);
            control.Getter = block => ReadyOf(block)?.Get(which) ?? which == SetupSwitch.Automatic;
            // Hidden where there is no setup to show, as on a projection, which never reads its storage.
            control.Visible = block => ReadyOf(block) != null;
            control.Setter = (block, on) => Instance?.SetSwitch(ReadyOf(block), which, on);
            MyAPIGateway.TerminalControls.AddControl<IMyShipConnector>(control);
        }

        // The connector of block with its saved setup read, so nothing done to it now is laid over by its first update; null
        // for a block that is no connector, or a projection, which never reads its storage and has no setup to change.
        static ConnectorBlock ReadyOf(IMyTerminalBlock block)
        {
            var connector = ConnectorBlock.Of(block);
            return connector != null && connector.ReadStorage() ? connector : null;
        }

        /// <inheritdoc />
        public override void UpdateAfterSimulation()
        {
            if (Jobs == null)
                return;
            // Timed for the performance game test, which proves the moving's cost by it: two reads of the clock a tick.
            var counts = Jobs.Counts;
            var started = Stopwatch.GetTimestamp();
            // Sorted first, so the moves of this tick move by the groups as they now are.
            Groups.Update();
            var sorted = Stopwatch.GetTimestamp();
            Jobs.Update();
            var moved = Stopwatch.GetTimestamp();
            Sync.Update();
            var ended = Stopwatch.GetTimestamp();
            counts.GroupsTicks += sorted - started;
            counts.LongestGroupsTicks = Math.Max(counts.LongestGroupsTicks, sorted - started);
            counts.SyncTicks += ended - moved;
            counts.Timed(ended - started);
            _admin.Timed(ended - started);
            // Removed from the world, as by a cleanup tool, it is made again: the game saves a removed one no more.
            if (_carrier != null && _carrier.IsGone)
            {
                _carrier = null;
                MyLog.Default.WriteLineAndConsole("SprocketConnector: the carrier of the moves under way was removed from the world; a new one is made");
            }

            // Made with the world's first move, so a world that never moves anything gets none, and never during a save or a join.
            // A save between that move starting and the next update, a tick at most, does not keep it.
            if (_carrier == null && !_carrierFailed && Jobs.HasMoves)
            {
                // Failed, moving goes on, unsaved: tried once only, not every tick.
                try
                {
                    _carrier = Carrier.Make();
                }
                catch (Exception failure)
                {
                    _carrierFailed = true;
                    MyLog.Default.WriteLineAndConsole("SprocketConnector: the moves under way cannot be saved with the world: " + failure);
                }
            }
        }

        /// <summary>Writes the moves under way into the carrier, as the world saves.</summary>
        /// <remarks>
        ///     The game asks for this before writing the entities, so it is the last moment the carrier's storage reaches the
        ///     save. It also asks as a player joins (its sources, 2026-11-24): the text is written then too, which costs one
        ///     line a move and sends nothing, but the carrier is never made here, mid-join, only in an update.
        /// </remarks>
        public override MyObjectBuilder_SessionComponent GetObjectBuilder()
        {
            // One removed since the last update is saved no more: the next update makes another, which the next save keeps.
            if (_carrier != null && !_carrier.IsGone)
            {
                // Guarded: a failure here would fail the player's save.
                try
                {
                    _carrier.Write(Jobs.Saved());
                }
                catch (Exception failure)
                {
                    MyLog.Default.WriteLineAndConsole("SprocketConnector: the moves under way could not be saved: " + failure);
                }
            }

            return base.GetObjectBuilder();
        }

        /// <inheritdoc />
        public override void Draw()
        {
            // The game calls Draw on every session component each frame, whatever its update order; the screen draws while open.
            _workspace?.Draw();
        }

        /// <inheritdoc />
        protected override void UnloadData()
        {
            if (MyAPIGateway.Gui != null)
                MyAPIGateway.Gui.GuiControlRemoved -= OnScreenClosed;
            // Leaving the world: an open screen closes and is let go without sending, as the channel goes with the world.
            _unloading = true;
            _admin?.Close();
            _workspace?.Dispose();
            _workspace = null;
            _actions?.Close();
            Exchanging?.Close();
            _sprocket?.Dispose();
            Jobs?.Close();
            Groups?.Close();
            Sync?.Close();
            _holds?.Close();
            _channel?.Dispose();
            Instance = null;
        }

        string TextsFolder => Path.Combine(ModContext.ModPath, "Data", "Localization");

        // The game announces no change of language; the options screen closing is where one can happen, and a closed
        // screen costs one comparison. Screens opened after it are made in the new language.
        void OnScreenClosed(object screen)
        {
            var language = MyAPIGateway.Session?.Config?.Language;
            if (language == null || language == Texts.Language)
                return;
            Texts.Load(TextsFolder, language.Value);
            MoveActions.ShowNames();
            // Item names come from the game in the player's language: the catalog is made again on the next open.
            _catalog = null;
        }

        /// <summary>Lets go of any hold on the setup screen of <paramref name="connector" />, closing on the server.</summary>
        public void ConnectorClosed(ConnectorBlock connector)
        {
            _holds?.Drop(connector.Block.EntityId);
            Jobs?.Closed(connector);
            Groups?.Remove(connector);
        }

        void SetSwitch(ConnectorBlock connector, SetupSwitch which, bool on)
        {
            if (connector == null || connector.Get(which) == on)
                return;
            connector.Set(which, on);
            Sync.ShareSwitch(connector, which);
        }

        // One admin window a machine; pressed again while open, it stays as it is.
        void OpenAdmin()
        {
            if (_workspace == null || _adminWindow != null || !AdminDesk.IsAllowed)
                return;
            var window = new AdminWindow(_workspace, _admin.AskBudget);
            Action<AdminStats> show = window.Show;
            _admin.Told += show;
            // After the window's own handler, which asks for a budget typed and not yet asked for.
            window.Closed += reason =>
            {
                _admin.Told -= show;
                _admin.Leave();
                _adminWindow = null;
            };
            _adminWindow = window;
            _admin.Watch();
        }

        // The screen opens only once the server grants it: one player at a time edits a connector's setup.
        void OpenSetup(ConnectorBlock connector)
        {
            if (connector == null || _workspace == null)
                return;
            var id = connector.Block.EntityId;
            // Pressed again while the window is open: it is open already. Pressed again while the server's answer is awaited,
            // it asks again, so an answer lost on the way never leaves the button dead.
            if (_open.ContainsKey(id))
                return;

            var asked = MyAPIGateway.Session.ElapsedPlayTime;
            _holds.Ask(id, opens =>
            {
                if (_open.ContainsKey(id))
                    return;
                // An answer long on its way finds a player who has given up, and a connector gone needs no word: its terminal
                // closes with it. Either way no screen opens.
                if (MyAPIGateway.Session.ElapsedPlayTime - asked >= SetupHolds.LongestWait || connector.Block.MarkedForClose || connector.Block.Closed)
                {
                    if (opens)
                        _holds.Release(id);
                    return;
                }

                // While another player has the screen open, this one cannot.
                if (!opens)
                {
                    ShowNotice("SprocketConnector.Setup.InUse");
                    return;
                }

                // Opening fails, as over a broken modded definition: the screen is handed back first, or no one could open it.
                try
                {
                    ShowSetup(connector);
                }
                catch (Exception failure)
                {
                    // Not thrown on: this runs in a network handler or a terminal action, where it would take the game down.
                    _open.Remove(id);
                    _holds.Release(id);
                    MyLog.Default.WriteLineAndConsole("SprocketConnector: the setup screen failed to open: " + failure);
                    ShowNotice("SprocketConnector.Setup.Failed");
                }
            });
        }

        // Opens the screen over a copy of the lists of the connector's group, as the server last sent them, or over draft where
        // given, a draft already edited and refused as too large, which the player is to trim.
        void ShowSetup(ConnectorBlock connector, ConnectorSetup edited = null, string editedGroup = null)
        {
            if (_catalog == null)
                _catalog = ItemCatalog.FromGame();
            var view = connector.View ?? new SetupView { Group = connector.GroupName };
            var group = editedGroup ?? view.Group;
            var draft = edited;
            if (draft == null)
            {
                draft = new ConnectorSetup();
                var shown = view.Find(group);
                if (shown?.Lists != null)
                    draft.Load(shown.Lists);
                else
                    draft.Load(connector.Setup.ToStored());
            }

            var tooLarge = false;
            SetupWindow window = null;
            window = new SetupWindow(_workspace, _catalog, Texts.Fill("SprocketConnector.Setup.Title", "name", connector.Block.CustomName), draft, view, name => Sync.Look(connector, name), () =>
            {
                // A connector already closed has nothing left to set up. One only marked for closing, as when its grid
                // streams out of this machine's range, still sends: the server, which keeps the block, takes or drops it.
                if (_unloading || connector.Block.Closed)
                    return;
                // Larger than the server takes, it would be refused without a word: the screen opens again on the same
                // draft instead, with the player told why, so nothing edited is lost.
                var stored = draft.ToStored();
                stored.Group = window.GroupName;
                var text = GameBinary.Pack(stored);
                if (ConnectorSetup.SizeOf(text) > ConnectorSetup.LongestDraft)
                {
                    tooLarge = true;
                    return;
                }

                Sync.ShareLists(connector, text);
            }, edited != null, group);
            // Let go after the draft is sent, which the window does first as it closes.
            var id = connector.Block.EntityId;
            Action<IMyEntity> gone = entity => window.Close();
            connector.Block.OnMarkForClose += gone;
            window.Closed += reason =>
            {
                connector.Block.OnMarkForClose -= gone;
                _open.Remove(id);
                // The hold stays the player's while the screen opens again for trimming, once: closed again still too large,
                // the edits are dropped, so a player who will not trim is never kept in the screen.
                if (tooLarge && !_unloading && !connector.Block.MarkedForClose)
                {
                    if (edited == null)
                    {
                        // Guarded as the first opening is: a failure here would otherwise take the game down and keep the hold.
                        try
                        {
                            ShowSetup(connector, draft, window.GroupName);
                            ShowNotice("SprocketConnector.Setup.TooLarge");
                        }
                        catch (Exception failure)
                        {
                            _open.Remove(id);
                            _holds.Release(id);
                            MyLog.Default.WriteLineAndConsole("SprocketConnector: the setup screen failed to open again: " + failure);
                            ShowNotice("SprocketConnector.Setup.Failed");
                        }

                        return;
                    }

                    ShowNotice("SprocketConnector.Setup.TooLargeDropped");
                }
                else if (tooLarge && !_unloading)
                    // Not opened again, as its connector is going: the edits are dropped, and the player told so.
                    ShowNotice("SprocketConnector.Setup.TooLargeDropped");

                if (!_unloading)
                    _holds.Release(id);
            };
            // Only now the window stands with its way back: a failure before this leaves no screen marked open.
            _open[id] = window;
        }

        // The server's answer to an open screen's ask for a setup group, or its refusal of lists the screen sent.
        void LookedUp(GroupLookup lookup)
        {
            if (_workspace == null)
                return;
            if (lookup.Says == GroupLookupSays.Refused)
            {
                ShowNotice("SprocketConnector.Setup.NotKept");
                return;
            }

            SetupWindow window;
            if (!_open.TryGetValue(lookup.Connector, out window) || window == null)
                return;
            if (lookup.Says == GroupLookupSays.Held)
                ShowNotice("SprocketConnector.Setup.GroupInUse");
            else if (lookup.Says == GroupLookupSays.TooLarge)
                ShowNotice("SprocketConnector.Setup.GroupTooLarge");
            window.Answer(lookup.Group, lookup.Says, lookup.View == null ? null : GameBinary.Unpack<GroupView>(lookup.View));
        }

        // Says why the setup screen did not open, under the text's key.
        void ShowNotice(string key)
        {
            MessageBox notice = null;
            notice = new MessageBox
            {
                // As every window of the mod's: the fill follows the game's interface background opacity.
                Base = { FollowsUserBackgroundOpacity = true },
                Message = Markdown.Parse(Texts.Get(key)),
                ShowsCancel = false,
                YesText = Texts.Get("SprocketConnector.Setup.Ok"),
                YesCommand = new RelayCommand(() => notice.Close())
            };
            _workspace.Open(notice);
        }
    }
}
