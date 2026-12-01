using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mal.SeScenario.GameTests;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces;
using Sandbox.ModAPI.Interfaces.Terminal;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using IngameItemType = VRage.Game.ModAPI.Ingame.MyItemType;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     The client's part of a joined run, as a player on a dedicated server uses the mod: the Automatic switch, the setup
    ///     screen, a Pull from the player's own toolbar, the exchanging state, a press on an enemy's connector, and the admin
    ///     window. What no other test shows: the mod's messages between a player's machine and a dedicated server.
    /// </summary>
    /// <remarks>
    ///     <see cref="JoinedServerGameTest" /> places the grids and checks the server's side; the two wait on each other's
    ///     <see cref="Signals" />. Each step goes through the path the mod's own controls call, below the screen.
    /// </remarks>
    public sealed class JoinedClientGameTest
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly IngameItemType Steel = IngameItemType.MakeComponent("SteelPlate");

        readonly GameTestReport _report;
        readonly Signals _signals;

        /// <summary>Creates the client's part, writing to the report of <paramref name="run" /> and signalling through its folder.</summary>
        public JoinedClientGameTest(GameTestRun run)
        {
            _report = run.Report;
            _signals = new Signals(run.Signals);
        }

        /// <summary>Waits for the server's grids, then plays each step and signals the server to check its side.</summary>
        public IEnumerator<int> Run()
        {
            try
            {
                var steps = Steps();
                while (steps.MoveNext())
                    yield return steps.Current;
            }
            finally
            {
                _signals.Raise("done");
            }
        }

        IEnumerator<int> Steps()
        {
            var connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            var sessionType = ModTypes.Find("SprocketConnector.ConnectorSession");
            var session = sessionType?.GetProperty("Instance").GetValue(null);
            if (connectorType == null || session == null)
            {
                _report.Fail("joined: mod found", "the mod's ConnectorBlock or session is not running");
                yield break;
            }

            IMyCubeGrid station = null, ship = null, openStation = null, enemyShip = null;
            for (var waited = 0; waited < 120 && (enemyShip == null || !_signals.IsRaised("placed")); waited++)
            {
                yield return GameTestTime.PerSecond;
                station = GridNamed(JoinedServerGameTest.StationName);
                ship = GridNamed(JoinedServerGameTest.ShipName);
                openStation = GridNamed(JoinedServerGameTest.OpenStationName);
                enemyShip = GridNamed(JoinedServerGameTest.EnemyName);
            }

            if (station == null || ship == null || openStation == null || enemyShip == null)
            {
                _report.Fail("joined: the server's grids reach the client", "the station, the ship, the open station or the enemy's ship is not here");
                yield break;
            }

            yield return 2 * GameTestTime.PerSecond;
            var shipConnector = DockedExchangeGameTest.Find<IMyShipConnector>(ship);
            var shipCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(ship);
            var shipTank = DockedExchangeGameTest.Find<IMyGasTank>(ship);
            var enemyConnector = DockedExchangeGameTest.Find<IMyShipConnector>(enemyShip);
            dynamic connector = connectorType.GetMethod("Of", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { shipConnector });

            // Automatic off, as the player unticks it in the terminal.
            shipConnector.SetValueBool("ConnectorExchange_Automatic", false);
            _signals.Raise("automatic-off");
            yield return 2 * GameTestTime.PerSecond;

            // The setup screen, granted by the server, edited and closed: the lists go to the server as it closes.
            var controls = new List<IMyTerminalControl>();
            MyAPIGateway.TerminalControls.GetControls<IMyShipConnector>(out controls);
            var setupButton = controls.Find(each => each.Id == "ConnectorExchange_Setup") as IMyTerminalControlButton;
            setupButton?.Action(shipConnector);
            var open = (System.Collections.IDictionary)sessionType.GetField("_open", Hidden).GetValue(session);
            for (var waited = 0; waited < 10 && !open.Contains(shipConnector.EntityId); waited++)
                yield return GameTestTime.PerSecond / 2;
            _report.Check("joined: the server grants the setup screen", open.Contains(shipConnector.EntityId), "no setup screen opened after pressing Transfer setup");
            if (!open.Contains(shipConnector.EntityId))
                yield break;

            // A group of its own, as the player types its name: the window takes it only once the server answers it is new.
            var window = open[shipConnector.EntityId];
            var group = window.GetType().GetField("_group", Hidden).GetValue(window);
            group.GetType().GetProperty("Text").SetValue(group, JoinedServerGameTest.ShipGroup);
            window.GetType().GetMethod("GroupCommitted", Hidden).Invoke(window, null);
            var groupName = window.GetType().GetProperty("GroupName");
            for (var waited = 0; waited < 10 && (string)groupName.GetValue(window) != JoinedServerGameTest.ShipGroup; waited++)
                yield return GameTestTime.PerSecond / 2;
            _report.Check("joined: the server answers a new group's name", (string)groupName.GetValue(window) == JoinedServerGameTest.ShipGroup,
                $"the window shows the group \"{groupName.GetValue(window)}\"; \"{JoinedServerGameTest.ShipGroup}\" expected");
            var draft = window.GetType().GetField("_draft", Hidden).GetValue(window);
            var lists = SetupNotation.Lists(connectorType.Assembly,
                "request Stock 300 MyObjectBuilder_Component/SteelPlate\nrequest Stock 100 MyObjectBuilder_GasProperties/Hydrogen\n");
            draft.GetType().GetMethod("Load").Invoke(draft, new[] { lists.GetType().GetMethod("ToStored").Invoke(lists, null) });
            window.GetType().GetField("_isEdited", Hidden).SetValue(window, true);
            window.GetType().GetField("_areListsEdited", Hidden).SetValue(window, true);
            window.GetType().GetMethod("Close").Invoke(window, null);
            _signals.Raise("setup-sent");
            yield return 4 * GameTestTime.PerSecond;
            _report.Check("joined: nothing moves with Automatic off", DockedExchangeGameTest.Amount(shipCargo, Steel) == 0,
                $"the ship holds {DockedExchangeGameTest.Amount(shipCargo, Steel)} steel plates before any press; none expected");
            _report.Note($"joined: the ship's lists as told to this client hold {SetupNotation.CountEntries(connector.Setup)} entries");

            // Pull from the player's own toolbar: it runs on this machine only, and the mod's message takes it to the server.
            var sawExchanging = false;
            shipConnector.GetActionWithName("ConnectorExchange_Pull")?.Apply(shipConnector);
            for (var waited = 0; waited < 60 && (DockedExchangeGameTest.Amount(shipCargo, Steel) < 300 || shipTank.FilledRatio < 0.999); waited++)
            {
                yield return GameTestTime.PerSecond / 2;
                sawExchanging |= (bool)connector.IsExchanging;
            }

            _report.Check("joined: a pull from the player's toolbar moves items", DockedExchangeGameTest.Amount(shipCargo, Steel) == 300,
                $"the ship holds {DockedExchangeGameTest.Amount(shipCargo, Steel)} steel plates; 300 expected");
            _report.Check("joined: and gas", shipTank.FilledRatio >= 0.999, $"the ship's tank is {shipTank.FilledRatio:P1} full; full expected");
            _report.Check("joined: the client sees the connector exchanging", sawExchanging, "the ship's connector never read as exchanging on this machine while it filled");
            for (var waited = 0; waited < 10 && (bool)connector.IsExchanging; waited++)
                yield return GameTestTime.PerSecond;
            _report.Check("joined: and done exchanging", !(bool)connector.IsExchanging, "the ship's connector still reads as exchanging on this machine once full");

            // The open station's screen, which another player has open: refused, then granted once they let go.
            var openConnector = DockedExchangeGameTest.Find<IMyShipConnector>(openStation);
            setupButton?.Action(openConnector);
            yield return 4 * GameTestTime.PerSecond;
            _report.Check("joined: a screen another player has open is refused", !open.Contains(openConnector.EntityId),
                "the open station's setup screen opened while another player held it");
            _signals.Raise("in-use-checked");
            for (var waited = 0; waited < 10 && !_signals.IsRaised("in-use-released"); waited++)
                yield return GameTestTime.PerSecond / 2;
            setupButton?.Action(openConnector);
            for (var waited = 0; waited < 10 && !open.Contains(openConnector.EntityId); waited++)
                yield return GameTestTime.PerSecond / 2;
            _report.Check("joined: and granted once they let go", open.Contains(openConnector.EntityId), "the open station's setup screen did not open after the other player let go");
            if (open.Contains(openConnector.EntityId))
            {
                var openWindow = open[openConnector.EntityId];
                openWindow.GetType().GetMethod("Close").Invoke(openWindow, null);
            }

            // A pull on the enemy's connector, which the player may not use.
            enemyConnector.GetActionWithName("ConnectorExchange_Pull")?.Apply(enemyConnector);
            _signals.Raise("enemy-pressed");
            for (var waited = 0; waited < 30 && !_signals.IsRaised("enemy-checked"); waited++)
                yield return GameTestTime.PerSecond;

            // The admin window, its stats from the server and a budget asked of it.
            var adminButton = controls.Find(each => each.Id == "ConnectorExchange_Admin") as IMyTerminalControlButton;
            _report.Check("joined: the admin sees the Admin button", adminButton != null && adminButton.Visible(shipConnector),
                $"the button is {(adminButton == null ? "missing" : "hidden")}; the player ranks {MyAPIGateway.Session.PromoteLevel}");
            adminButton?.Action(shipConnector);
            yield return 3 * GameTestTime.PerSecond;
            var adminWindow = sessionType.GetField("_adminWindow", Hidden).GetValue(session);
            if (adminWindow == null)
            {
                _report.Fail("joined: the Admin button opens the window", "no admin window is open after pressing the button");
                yield break;
            }

            var update = Text(adminWindow, "_update");
            _report.Check("joined: the server's stats reach the admin", update != null && update.Contains("ms"), $"the time taken reads \"{update}\"");
            _report.Note($"joined: {update}; budget used up {Text(adminWindow, "_limited")}; transfers {Text(adminWindow, "_transfers")}; docked {Text(adminWindow, "_pairs")}");
            var desk = sessionType.GetField("_admin", Hidden).GetValue(session);
            desk.GetType().GetMethod("AskBudget").Invoke(desk, new object[] { 0.5 });
            yield return 2 * GameTestTime.PerSecond;
            _signals.Raise("admin-asked");
            yield return 2 * GameTestTime.PerSecond;
            var box = adminWindow.GetType().GetField("_budget", Hidden).GetValue(adminWindow);
            var shown = (double)box.GetType().GetProperty("Value").GetValue(box);
            _report.Check("joined: the window shows the budget the server holds", shown == 0.5, $"the box holds {shown}; 0.5 expected");
            desk.GetType().GetMethod("AskBudget").Invoke(desk, new object[] { 1.0 });
            adminWindow.GetType().GetMethod("Close").Invoke(adminWindow, null);
            yield return GameTestTime.PerSecond;

            // A pair beyond the sync distance starts exchanging, and the player then goes there: what was set and what goes on
            // reaches a player arriving late.
            _report.Check("joined: the late pair is out of the player's range", GridNamed(JoinedServerGameTest.LateShipName) == null,
                "the late ship is on this machine before the player went there");
            _signals.Raise("late-go");
            var character = MyAPIGateway.Session.Player?.Character;
            // As the admin menu teleports: the player's machine asks the server, which moves the character.
            Sandbox.Engine.Multiplayer.MyMultiplayer.TeleportControlledEntity(JoinedServerGameTest.LateStation + new VRageMath.Vector3D(0, 20, -10));
            IMyCubeGrid lateShip = null, lateStation = null;
            for (var waited = 0; waited < 30 && (lateShip == null || lateStation == null); waited++)
            {
                yield return GameTestTime.PerSecond / 2;
                lateShip = GridNamed(JoinedServerGameTest.LateShipName);
                lateStation = GridNamed(JoinedServerGameTest.LateStationName);
            }

            if (lateShip == null || lateStation == null)
                _report.Fail("joined: the late pair reaches the player", $"the late station or ship did not stream in; the player is at {character?.GetPosition()}");
            else
            {
                yield return GameTestTime.PerSecond;
                dynamic lateShipConnector = connectorType.GetMethod("Of", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new object[] { DockedExchangeGameTest.Find<IMyShipConnector>(lateShip) });
                dynamic lateStationConnector = connectorType.GetMethod("Of", BindingFlags.Public | BindingFlags.Static)
                    .Invoke(null, new object[] { DockedExchangeGameTest.Find<IMyShipConnector>(lateStation) });
                var lateSawExchanging = false;
                for (var waited = 0; waited < 20 && !lateSawExchanging; waited++)
                {
                    yield return GameTestTime.PerSecond / 2;
                    lateSawExchanging = (bool)lateShipConnector.IsExchanging || (bool)lateStationConnector.IsExchanging;
                }

                _report.Check("joined: a player arriving late sees the exchange going on", lateSawExchanging,
                    $"neither late connector read as exchanging here; the ship's tank is {DockedExchangeGameTest.Find<IMyGasTank>(lateShip).FilledRatio:P1} full");
                int shipEntries = SetupNotation.CountEntries(lateShipConnector.Setup);
                int stationEntries = SetupNotation.CountEntries(lateStationConnector.Setup);
                _report.Check("joined: and the setups made before", shipEntries == 1 && stationEntries == 1,
                    $"the late ship's lists hold {shipEntries} entries here and the station's {stationEntries}; 1 and 1 expected");
            }

            // The carrier is the server's alone.
            _report.Check("joined: no carrier reaches the player", JoinedServerGameTest.CarrierCount() == 0, $"{JoinedServerGameTest.CarrierCount()} carriers on this machine; none expected");
        }

        static IMyCubeGrid GridNamed(string name)
        {
            var found = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(found, entity => entity is IMyCubeGrid && entity.DisplayName == name);
            return found.FirstOrDefault() as IMyCubeGrid;
        }

        static string Text(object window, string field)
        {
            var label = window.GetType().GetField(field, Hidden).GetValue(window);
            return label?.GetType().GetProperty("Text").GetValue(label) as string;
        }
    }
}
