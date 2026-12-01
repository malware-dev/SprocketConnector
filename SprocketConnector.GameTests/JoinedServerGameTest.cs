using System;
using System.Collections.Generic;
using System.Reflection;
using Mal.SeScenario.GameTests;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;
using IngameItemType = VRage.Game.ModAPI.Ingame.MyItemType;
using ConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     The dedicated server's part of a joined run: it places the constructs the joined client works on, and checks that
    ///     what the client did reached the server. What no other test shows: the mod's messages between a player's machine and
    ///     a dedicated server.
    /// </summary>
    /// <remarks>
    ///     <see cref="JoinedClientGameTest" /> is the client's part; the two wait on each other's <see cref="Signals" />. The
    ///     player joining is made an admin, as the admin window needs. Grids are owned by nobody, which every player may use,
    ///     but for the enemy's ship, owned by an identity of its own that shares nothing.
    /// </remarks>
    public sealed class JoinedServerGameTest
    {
        /// <summary>Where the station of the joined run stands.</summary>
        public static readonly Vector3D Station = new Vector3D(0, 60, 500);

        /// <summary>Where the open station, which the enemy's ship docks to, stands.</summary>
        public static readonly Vector3D OpenStation = new Vector3D(30, 60, 500);

        /// <summary>Where the late station stands: beyond the world's sync distance from the player, until the player goes there.</summary>
        public static readonly Vector3D LateStation = new Vector3D(10000, 60, 500);

        /// <summary>The names the client finds the grids by.</summary>
        public const string StationName = "Joined Station", ShipName = "Joined Ship", OpenStationName = "Joined Open Station", EnemyName = "Joined Enemy Ship",
            LateStationName = "Late Station", LateShipName = "Late Ship";

        /// <summary>The group the player puts the ship's connector in.</summary>
        public const string ShipGroup = "Refuel";

        // The other player holding the open station's setup screen: a Steam id no one has.
        const ulong OtherPlayer = 1;

        static readonly IngameItemType Steel = IngameItemType.MakeComponent("SteelPlate");

        readonly GameTestReport _report;
        readonly Signals _signals;
        Type _connectorType;

        /// <summary>Creates the server's part, writing to the report of <paramref name="run" /> and signalling through its folder.</summary>
        public JoinedServerGameTest(GameTestRun run)
        {
            _report = run.Report;
            _signals = new Signals(run.Signals);
        }

        /// <summary>Waits for the player, places the grids, and checks each step the client signals until it is done.</summary>
        public IEnumerator<int> Run()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            var sessionType = ModTypes.Find("SprocketConnector.ConnectorSession");
            if (_connectorType == null || sessionType == null)
            {
                _report.Fail("joined: mod found", "the mod's ConnectorBlock or session is not loaded");
                yield break;
            }

            var players = new List<IMyPlayer>();
            for (var waited = 0; waited < 180 && players.Count == 0; waited++)
            {
                yield return GameTestTime.PerSecond;
                players.Clear();
                MyAPIGateway.Players.GetPlayers(players);
            }

            if (players.Count == 0)
            {
                _report.Fail("joined: a player joins", "no player joined within three minutes");
                yield break;
            }

            var player = players[0];
            MySession.Static.SetUserPromoteLevel(player.SteamUserId, MyPromoteLevel.Admin);
            _report.Note($"joined: {player.DisplayName} joined, made an admin");

            var enemy = MySession.Static.Players.CreateNewIdentity("Connector Test Enemy").IdentityId;
            var station = GasExchangeGameTest.Place(StationName, Station, Vector3.Forward, true, 1f);
            var ship = GasExchangeGameTest.Place(ShipName, Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false, 0f);
            var openStation = DockedExchangeGameTest.Place(OpenStationName, OpenStation, Vector3.Forward, true, 0);
            var enemyShip = DockedExchangeGameTest.Place(EnemyName, OpenStation + new Vector3D(0, 0, -2.5), Vector3.Backward, false, enemy);
            var lateStation = GasExchangeGameTest.Place(LateStationName, LateStation, Vector3.Forward, true, 1f);
            var lateShip = GasExchangeGameTest.Place(LateShipName, LateStation + new Vector3D(0, 0, -2.5), Vector3.Backward, false, 0f);
            try
            {
                yield return 6 * GameTestTime.PerSecond;
                var stationConnector = DockedExchangeGameTest.Find<IMyShipConnector>(station);
                var shipConnector = DockedExchangeGameTest.Find<IMyShipConnector>(ship);
                var openConnector = DockedExchangeGameTest.Find<IMyShipConnector>(openStation);
                var enemyConnector = DockedExchangeGameTest.Find<IMyShipConnector>(enemyShip);
                var enemyCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(enemyShip);

                // The station gives all its steel and hydrogen; the ship is the player's to set up.
                DockedExchangeGameTest.Add(DockedExchangeGameTest.Find<IMyCargoContainer>(station), Steel, 500);
                SetUp(stationConnector, "offer None 0 MyObjectBuilder_Component/SteelPlate\noffer None 0 MyObjectBuilder_GasProperties/Hydrogen\n");
                // The open station offers steel and the enemy's ship wants it, both manual: only a press would move it.
                DockedExchangeGameTest.Add(DockedExchangeGameTest.Find<IMyCargoContainer>(openStation), Steel, 100);
                SetUp(openConnector, "manual\noffer None 0 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(enemyConnector, "manual\nrequest None 0 MyObjectBuilder_Component/SteelPlate\n");
                stationConnector.Connect();
                openConnector.Connect();
                // The late pair trades hydrogen once docked, which happens only as the player sets out for it.
                var lateConnector = DockedExchangeGameTest.Find<IMyShipConnector>(lateStation);
                SetUp(lateConnector, "offer None 0 MyObjectBuilder_GasProperties/Hydrogen\n");
                SetUp(DockedExchangeGameTest.Find<IMyShipConnector>(lateShip), "request Stock 100 MyObjectBuilder_GasProperties/Hydrogen\n");
                // Another player has the open station's setup screen open.
                dynamic session = sessionType.GetProperty("Instance").GetValue(null);
                object holds = sessionType.GetField("_holds", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(session);
                var isHeld = (bool)holds.GetType().GetMethod("Take", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(holds, new object[] { openConnector.EntityId, OtherPlayer, enemy });
                _report.Check("joined: another player holds the open station's screen", isHeld, "the server did not give the hold to the other player");
                yield return 2 * GameTestTime.PerSecond;
                _report.Check("joined: connectors locked", stationConnector.Status == ConnectorStatus.Connected && openConnector.Status == ConnectorStatus.Connected,
                    $"the station's connector is {stationConnector.Status}, the open station's {openConnector.Status}");
                _signals.Raise("placed");

                var heard = new HashSet<string>();
                for (var waited = 0; waited < 600 && !_signals.IsRaised("done"); waited++)
                {
                    yield return GameTestTime.PerSecond / 2;
                    if (Hears("automatic-off", heard))
                    {
                        // The signal's file can beat the switch's message over the network.
                        for (var tries = 0; tries < 10 && (bool)Connector(shipConnector).IsAutomatic; tries++)
                            yield return GameTestTime.PerSecond / 2;
                        bool isAutomatic = Connector(shipConnector).IsAutomatic;
                        _report.Check("joined: a switch the player sets reaches the server", !isAutomatic, $"the ship's connector is automatic: {isAutomatic}; false expected");
                    }

                    if (Hears("setup-sent", heard))
                    {
                        yield return 2 * GameTestTime.PerSecond;
                        int entries = SetupNotation.CountEntries(Connector(shipConnector).Setup);
                        _report.Check("joined: the lists the player sets reach the server", entries == 2, $"the ship's setup holds {entries} entries on the server; 2 expected");
                        string group = Connector(shipConnector).GroupName;
                        _report.Check("joined: the group the player names reaches the server", group == ShipGroup, $"the ship's connector is in \"{group}\"; \"{ShipGroup}\" expected");
                    }

                    if (Hears("in-use-checked", heard))
                    {
                        holds.GetType().GetMethod("Let", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(holds, new object[] { openConnector.EntityId, OtherPlayer });
                        _signals.Raise("in-use-released");
                    }

                    if (Hears("late-go", heard))
                        lateConnector.Connect();

                    if (Hears("admin-asked", heard))
                    {
                        double budget = session.Jobs.MillisecondsPerTick;
                        _report.Check("joined: a budget the admin asks for reaches the server", budget == 0.5, $"moving may take {budget} ms a tick; 0.5 expected");
                    }

                    if (Hears("enemy-pressed", heard))
                    {
                        yield return 5 * GameTestTime.PerSecond;
                        var held = DockedExchangeGameTest.Amount(enemyCargo, Steel);
                        _report.Check("joined: a press on a connector the player may not use moves nothing", held == 0,
                            $"the enemy's ship holds {held} steel plates after the player pulled on its connector; none expected");
                        // The same pull, run on the server as a timer block runs it: whether the game's own conveyor check lets it.
                        enemyConnector.GetActionWithName("ConnectorExchange_Pull")?.Apply(enemyConnector);
                        yield return 5 * GameTestTime.PerSecond;
                        _report.Note($"joined: run on the server, the enemy's pull from a station owned by nobody left it {DockedExchangeGameTest.Amount(enemyCargo, Steel)} steel plates");
                        _signals.Raise("enemy-checked");
                    }
                }

                _report.Check("joined: the client finishes", _signals.IsRaised("done"), "the client did not signal it was done within five minutes");
                _report.Check("joined: the carrier is kept on the server", CarrierCount() == 1, $"{CarrierCount()} carriers on the server; 1 expected");
            }
            finally
            {
                lateShip?.Close();
                lateStation?.Close();
                enemyShip?.Close();
                openStation?.Close();
                ship?.Close();
                station?.Close();
            }
        }

        /// <summary>Returns how many entities hold the mod's carrier, by its key in their storage.</summary>
        public static int CarrierCount()
        {
            var key = (Guid)ModTypes.Find("SprocketConnector.Moving.Carrier").GetField("Key").GetValue(null);
            var found = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(found, entity => entity.Storage != null && entity.Storage.ContainsKey(key));
            return found.Count;
        }

        // Whether the signal name is raised and not yet heard, marking it heard.
        bool Hears(string name, HashSet<string> heard) => !heard.Contains(name) && _signals.IsRaised(name) && heard.Add(name);

        // The mod's part of the connector block.
        dynamic Connector(IMyShipConnector block) => _connectorType.GetMethod("Of", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { block });

        // The connector's setup, in the test notation.
        void SetUp(IMyShipConnector block, string text)
        {
            var connector = Connector(block);
            connector.ReadStorage();
            SetupNotation.Apply((object)connector, text);
        }
    }
}
