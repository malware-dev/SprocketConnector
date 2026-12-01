using System;
using System.Collections.Generic;
using System.Reflection;
using Mal.SeScenario.GameTests;
using Sandbox.Common.ObjectBuilders;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;
using IngameItemType = VRage.Game.ModAPI.Ingame.MyItemType;
using ConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     Items move between two docked constructs as their connectors' lists say: by themselves as the connectors lock, by
    ///     the Pull action, and out of a connector kept clear. What no harness can show: that the game's conveyor check,
    ///     transfers and events behave as the mod assumes.
    /// </summary>
    /// <remarks>
    ///     A static station and a free ship, each a cargo container behind a connector, are placed facing each other. The
    ///     game compiles the mod into an assembly of its own whose types no plugin can name, so they are found by name and
    ///     reached through dynamic.
    /// </remarks>
    public sealed class DockedExchangeGameTest
    {
        static readonly Vector3D Station = new Vector3D(0, 60, 300);
        static readonly IngameItemType Steel = IngameItemType.MakeComponent("SteelPlate");
        static readonly IngameItemType Iron = IngameItemType.MakeIngot("Iron");

        readonly GameTestReport _report;
        Type _connectorType;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public DockedExchangeGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Places the two constructs, locks them, and checks what moves.</summary>
        public IEnumerator<int> Run()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            _report.Check("mod found", _connectorType != null, _connectorType != null ? "the mod's ConnectorBlock is loaded" : "the mod's ConnectorBlock is not loaded");
            if (_connectorType == null)
                yield break;

            var station = Place("Station", Station, Vector3.Forward, true);
            IMyCubeGrid ship = null;
            try
            {
                if (station == null)
                {
                    _report.Fail("station placed", "the station was not placed");
                    yield break;
                }

                // The ship's connector faces the station's, a cell's length away, as a pilot brings one in.
                ship = Place("Ship", Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false);
                if (ship == null)
                {
                    _report.Fail("ship placed", "the ship was not placed");
                    yield break;
                }

                // The mod takes locks in the world's first five seconds as links the game makes again on loading.
                yield return 6 * GameTestTime.PerSecond;
                var stationConnector = Find<IMyShipConnector>(station);
                var stationCargo = Find<IMyCargoContainer>(station);
                var shipConnector = Find<IMyShipConnector>(ship);
                var shipCargo = Find<IMyCargoContainer>(ship);
                _report.Note($"power: station {station.ResourceDistributor?.ResourceState}, ship {ship.ResourceDistributor?.ResourceState}");
                _report.Check("conveyors joined on each side",
                    stationCargo.GetInventory().IsConnectedTo(stationConnector.GetInventory()) && shipCargo.GetInventory().IsConnectedTo(shipConnector.GetInventory()),
                    "each cargo container reaches its own connector");

                // The station gives steel above 200; the ship keeps 1000 in stock. 500 held: 300 move, by themselves on locking.
                Add(stationCargo, Steel, 500);
                SetUp(stationConnector, "offer Stock 200 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipConnector, "request Stock 1000 MyObjectBuilder_Component/SteelPlate\n");
                _report.Note($"connectors before locking: station {stationConnector.Status}, ship {shipConnector.Status}");
                stationConnector.Connect();
                yield return GameTestTime.PerSecond;
                _report.Check("connectors locked", stationConnector.Status == ConnectorStatus.Connected,
                    $"the station's connector is {stationConnector.Status}, the ship's {shipConnector.Status}");
                if (stationConnector.Status != ConnectorStatus.Connected)
                    yield break;

                for (var waited = 0; waited < 20 && Amount(shipCargo, Steel) < 300; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("automatic exchange on lock", Amount(stationCargo, Steel) == 200 && Amount(shipCargo, Steel) == 300,
                    $"the station holds {Amount(stationCargo, Steel)} steel plates and the ship {Amount(shipCargo, Steel)}; 200 and 300 were expected");

                // The ship pulls every ingot the station gives: its iron, by the Pull action run on the server, as a timer runs it.
                Add(stationCargo, Iron, 40);
                SetUp(stationConnector, "offer None 0 MyObjectBuilder_Ingot/Iron\n");
                SetUp(shipConnector, "request None 0 kind:Ingot\n");
                shipConnector.GetActionWithName("ConnectorExchange_Pull")?.Apply(shipConnector);
                for (var waited = 0; waited < 20 && Amount(shipCargo, Iron) < 40; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("pull by action", Amount(shipCargo, Iron) == 40 && Amount(stationCargo, Iron) == 0,
                    $"the ship holds {Amount(shipCargo, Iron)} iron ingots and the station {Amount(stationCargo, Iron)}; 40 and 0 were expected");

                // Kept clear, what lands in the ship's connector goes on into its cargo container.
                SetUp(shipConnector, "keep clear\n");
                Add(shipConnector, Iron, 10);
                for (var waited = 0; waited < 10 && Amount(shipConnector, Iron) > 0; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("keep clear", Amount(shipConnector, Iron) == 0 && Amount(shipCargo, Iron) == 50,
                    $"the ship's connector holds {Amount(shipConnector, Iron)} iron ingots and its cargo {Amount(shipCargo, Iron)}; 0 and 50 were expected");
                if (Amount(shipConnector, Iron) > 0)
                {
                    // Told apart: the event that wakes the job, or the job's moving.
                    dynamic session = ModTypes.Find("SprocketConnector.ConnectorSession").GetProperty("Instance").GetValue(null);
                    session.Jobs.KeepClear(Connector(shipConnector), false);
                    yield return 5 * GameTestTime.PerSecond;
                    _report.Note($"keep clear started by hand: the ship's connector holds {Amount(shipConnector, Iron)} iron ingots and its cargo {Amount(shipCargo, Iron)}");
                }

                // With no setup on either side, locking again moves nothing.
                stationConnector.Disconnect();
                SetUp(stationConnector, "");
                SetUp(shipConnector, "");
                Add(stationCargo, Steel, 100);
                yield return GameTestTime.PerSecond;
                stationConnector.Connect();
                yield return 5 * GameTestTime.PerSecond;
                _report.Check("no setup moves nothing", Amount(shipCargo, Steel) == 300,
                    $"the ship holds {Amount(shipCargo, Steel)} steel plates after locking with no setups; 300 were expected");

                // Unlocked and locked again at once, the pair exchanges afresh: the ship keeps 400 in stock and gets 100 more.
                SetUp(stationConnector, "offer Stock 0 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipConnector, "request Stock 400 MyObjectBuilder_Component/SteelPlate\n");
                stationConnector.Disconnect();
                stationConnector.Connect();
                for (var waited = 0; waited < 20 && Amount(shipCargo, Steel) < 400; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("relock exchanges again", Amount(shipCargo, Steel) == 400,
                    $"the ship holds {Amount(shipCargo, Steel)} steel plates after unlocking and locking at once; 400 were expected");

                // A total of 50, pulled against a request for all: exactly 50 move, and the used-up total goes from the list.
                var stationHeld = Amount(stationCargo, Steel);
                SetUp(stationConnector, "offer Total 50 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipConnector, "request None 0 MyObjectBuilder_Component/SteelPlate\n");
                shipConnector.GetActionWithName("ConnectorExchange_Pull")?.Apply(shipConnector);
                for (var waited = 0; waited < 20 && Amount(shipCargo, Steel) < 450; waited++)
                    yield return GameTestTime.PerSecond;
                yield return 2 * GameTestTime.PerSecond;
                int left = SetupNotation.CountEntries(Connector(stationConnector).Setup);
                _report.Check("a total counts down and goes", Amount(shipCargo, Steel) == 450 && Amount(stationCargo, Steel) == stationHeld - 50 && left == 0,
                    $"the ship holds {Amount(shipCargo, Steel)} steel plates and the station {Amount(stationCargo, Steel)}; 450 and {stationHeld - 50} were expected, "
                    + $"and the station's setup holds {left} entries, none expected");
            }
            finally
            {
                ship?.Close();
                station?.Close();
            }
        }

        // A grid of a connector at its origin, facing forward, with a small cargo container behind it and a charged battery
        // above that, owned by ownedBy, or by the player where none is given.
        internal static IMyCubeGrid Place(string name, Vector3D position, Vector3 forward, bool isStatic, long? ownedBy = null)
        {
            var owner = ownedBy ?? MyAPIGateway.Session.Player?.IdentityId ?? 0;
            var grid = new MyObjectBuilder_CubeGrid
            {
                DisplayName = name,
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = isStatic,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(position, forward, Vector3.Up),
                CubeBlocks = new List<MyObjectBuilder_CubeBlock>
                {
                    new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(0, 0, 0), CustomName = name + " Connector", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(0, 0, 1), CustomName = name + " Cargo", Owner = owner, BuiltBy = owner },
                    // Conveyor lines carry nothing on a grid without power.
                    new MyObjectBuilder_BatteryBlock { SubtypeName = "LargeBlockBatteryBlock", Min = new SerializableVector3I(0, 1, 1), CustomName = name + " Battery", Owner = owner, BuiltBy = owner, CurrentStoredPower = 3f, Enabled = true }
                }
            };
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }

        internal static T Find<T>(IMyCubeGrid grid) where T : class
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks, slim => slim.FatBlock is T);
            return blocks.Count > 0 ? blocks[0].FatBlock as T : null;
        }

        internal static void Add(IMyEntity block, IngameItemType type, int amount)
        {
            var content = (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject((MyDefinitionId)type);
            block.GetInventory().AddItems(amount, content);
        }

        internal static double Amount(IMyEntity block, IngameItemType type) => (double)block.GetInventory().GetItemAmount(type);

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
