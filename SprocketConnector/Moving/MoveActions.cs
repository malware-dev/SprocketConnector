using System.Collections.Generic;
using System.Text;
using Mal.MdkModMixin.Network;
using Sandbox.ModAPI;

namespace SprocketConnector.Moving
{
    /// <summary>The connector's Push and Pull actions, and the message a player's toolbar sends for them.</summary>
    /// <remarks>
    ///     A press on the server (a button panel, timer block, event controller, programmable block or a host's toolbar) starts
    ///     its move there and then, with no player to check: the game applied its own rules as the block's toolbar was set up. A
    ///     press on a player's own toolbar, which the game runs only on that player's machine, is sent to the server, which
    ///     moves only for a sender with access to the connector.
    /// </remarks>
    public class MoveActions
    {
        // The ids of the actions; fixed once released, as toolbars, timers and scripts name them.
        const string PushId = "ConnectorExchange_Push";
        const string PullId = "ConnectorExchange_Pull";

        // Static because the game keeps a block type's actions for the whole run, world after world.
        static bool _actionsAdded;

        // The actions' names by text key: the game holds each as text, filled again as the language changes.
        static readonly Dictionary<string, StringBuilder> _names = new Dictionary<string, StringBuilder>();

        readonly NetworkChannel _channel;
        readonly MoveJobs _jobs;
        readonly bool _isServer;

        /// <summary>Initializes the actions' message handling on <paramref name="channel" />, which must carry the types <see cref="Carry" /> adds, starting moves with <paramref name="jobs" />.</summary>
        public MoveActions(NetworkChannel channel, MoveJobs jobs)
        {
            _channel = channel;
            _jobs = jobs;
            _isServer = NetworkChannel.Network.IsServer;
            if (_isServer)
                _channel.ListenFor<MoveRequest>(Requested);
        }

        /// <summary>Adds the message types the actions send to <paramref name="builder" />.</summary>
        public static NetworkChannel.Builder Carry(NetworkChannel.Builder builder) =>
            builder.UsingModel<MoveRequest>(MoveRequest.SizeOf, MoveRequest.Read, MoveRequest.Write);

        /// <summary>Stops listening.</summary>
        public void Close()
        {
            if (_isServer)
                _channel.StopListeningFor<MoveRequest>(Requested);
        }

        /// <summary>Adds the Push and Pull actions to connectors, once a game run; they reach the running session through <paramref name="current" />.</summary>
        public static void AddActions(System.Func<MoveActions> current)
        {
            if (_actionsAdded)
                return;
            _actionsAdded = true;
            AddAction(PushId, MoveDirection.Push, "SprocketConnector.Action.Push", @"Textures\GUI\Icons\Actions\Increase.dds", current);
            AddAction(PullId, MoveDirection.Pull, "SprocketConnector.Action.Pull", @"Textures\GUI\Icons\Actions\Decrease.dds", current);
        }

        /// <summary>Fills the actions' names again from the texts, after the language changes.</summary>
        public static void ShowNames()
        {
            foreach (var name in _names)
                name.Value.Clear().Append(Texts.Get(name.Key));
        }

        static void AddAction(string id, MoveDirection direction, string name, string icon, System.Func<MoveActions> current)
        {
            var action = MyAPIGateway.TerminalControls.CreateAction<IMyShipConnector>(id);
            action.Name = _names[name] = new StringBuilder(Texts.Get(name));
            action.Icon = icon;
            action.ValidForGroups = true;
            action.Enabled = block => ConnectorBlock.Of(block) != null;
            action.Writer = (block, text) => { };
            action.Action = block => current()?.Press(ConnectorBlock.Of(block), direction);
            MyAPIGateway.TerminalControls.AddAction<IMyShipConnector>(action);
        }

        void Press(ConnectorBlock connector, MoveDirection direction)
        {
            if (connector == null)
                return;
            try
            {
                if (_isServer)
                    Start(connector, direction);
                else
                    _channel.SendToServer(new MoveRequest { Connector = connector.Block.EntityId, Direction = direction }, true);
            }
            catch (System.Exception failure)
            {
                Log(failure);
            }
        }

        void Requested(ushort channelId, MoveRequest request, ulong sender, bool fromServer)
        {
            try
            {
                var connector = ConnectorBlock.Of(MyAPIGateway.Entities.GetEntityById(request.Connector) as IMyTerminalBlock);
                if (connector == null || !Access.MayUse(connector.Block, sender))
                    return;
                Start(connector, request.Direction);
            }
            catch (System.Exception failure)
            {
                Log(failure);
            }
        }

        /// <summary>Presses Push or Pull, as <paramref name="direction" /> says, on <paramref name="connector" />, on the server.</summary>
        /// <returns>The record carrying the press out, or null where the connector is not locked to another with both setups read.</returns>
        /// <remarks>Pull on a connector is a push from the one it is locked to: one routine, either way round.</remarks>
        public MoveJob Start(ConnectorBlock connector, MoveDirection direction)
        {
            var other = Docked(connector);
            if (other == null)
                return null;
            return direction == MoveDirection.Push ? _jobs.Press(connector, other) : _jobs.Press(other, connector);
        }

        // A press runs in a toolbar, timer or network handler, where a throw would take the game down: it is logged instead.
        static void Log(System.Exception failure) =>
            VRage.Utils.MyLog.Default.WriteLineAndConsole("SprocketConnector: a Push or Pull, pressed or requested, could not start a move: " + failure);

        /// <summary>Returns the mod's part of the connector <paramref name="connector" /> is locked to, both setups read; null where it is not locked.</summary>
        public static ConnectorBlock Docked(ConnectorBlock connector)
        {
            if (connector.Block.Status != Sandbox.ModAPI.Ingame.MyShipConnectorStatus.Connected)
                return null;
            var other = ConnectorBlock.Of(connector.Block.OtherConnector);
            return other != null && connector.ReadStorage() && other.ReadStorage() ? other : null;
        }
    }
}
