using System.Collections.Generic;
using System.Reflection;
using Mal.SeScenario.GameTests;
using Sandbox.Common.ObjectBuilders;
using Sandbox.ModAPI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRageMath;
using IngameItemType = VRage.Game.ModAPI.Ingame.MyItemType;
using ConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     An exchange stays open while its ship is docked: a welder ship docked at a station out of steel gets its plates once a
    ///     cargo ship docks elsewhere on the station and unloads them, with no press. What no harness can show: that the
    ///     delivery wakes the waiting exchange in the real game, through the station's own conveyors.
    /// </summary>
    /// <remarks>
    ///     The station has two connectors, each with a cargo container behind it, the two joined by a conveyor tube, and a
    ///     battery. Ship A requests a stock of 300 steel plates; ship B offers all its 500; the station offers and requests all.
    /// </remarks>
    public sealed class OpenExchangeGameTest
    {
        static readonly Vector3D Station = new Vector3D(0, 60, 600);
        static readonly IngameItemType Steel = IngameItemType.MakeComponent("SteelPlate");

        readonly GameTestReport _report;
        System.Type _connectorType;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public OpenExchangeGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Docks the welder ship first, then the cargo ship, and checks the welder ship got its plates.</summary>
        public IEnumerator<int> Run()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            if (_connectorType == null)
            {
                _report.Fail("open: mod found", "the mod's ConnectorBlock is not loaded");
                yield break;
            }

            var station = PlaceStation(Station);
            var shipA = DockedExchangeGameTest.Place("Welder Ship", Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false);
            var shipB = DockedExchangeGameTest.Place("Cargo Ship", Station + new Vector3D(5, 0, -2.5), Vector3.Backward, false);
            try
            {
                if (station == null || shipA == null || shipB == null)
                {
                    _report.Fail("open: grids placed", "the station or a ship was not placed");
                    yield break;
                }

                yield return 6 * GameTestTime.PerSecond;
                var stationConnectors = new List<IMyShipConnector>();
                var blocks = new List<IMySlimBlock>();
                station.GetBlocks(blocks, slim => slim.FatBlock is IMyShipConnector);
                foreach (var slim in blocks)
                    stationConnectors.Add((IMyShipConnector)slim.FatBlock);
                var shipAConnector = DockedExchangeGameTest.Find<IMyShipConnector>(shipA);
                var shipBConnector = DockedExchangeGameTest.Find<IMyShipConnector>(shipB);
                var shipACargo = DockedExchangeGameTest.Find<IMyCargoContainer>(shipA);
                var shipBCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(shipB);
                if (stationConnectors.Count != 2 || shipAConnector == null || shipBConnector == null || shipACargo == null || shipBCargo == null)
                {
                    _report.Fail("open: blocks found", $"the station has {stationConnectors.Count} connectors, 2 expected, or a ship's block is missing");
                    yield break;
                }

                // The two station connectors in their places: the one at the grid's origin faces ship A.
                var forA = stationConnectors[0].Position == Vector3I.Zero ? stationConnectors[0] : stationConnectors[1];
                var forB = forA == stationConnectors[0] ? stationConnectors[1] : stationConnectors[0];
                _report.Check("open: the station's conveyors are joined", forA.GetInventory().IsConnectedTo(forB.GetInventory()),
                    "the station's two connectors reach each other through its cargo and tube");

                foreach (var connector in stationConnectors)
                    SetUp(connector, "offer None 0 MyObjectBuilder_Component/SteelPlate\nrequest None 0 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipAConnector, "request Stock 300 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipBConnector, "offer None 0 MyObjectBuilder_Component/SteelPlate\n");
                DockedExchangeGameTest.Add(shipBCargo, Steel, 500);

                // The welder ship docks at a station with no steel: nothing to move, and its exchange stays open, idle.
                forA.Connect();
                yield return 5 * GameTestTime.PerSecond;
                _report.Check("open: the welder ship docks to an empty station", forA.Status == ConnectorStatus.Connected && DockedExchangeGameTest.Amount(shipACargo, Steel) == 0,
                    $"the station's connector is {forA.Status}, and the welder ship holds {DockedExchangeGameTest.Amount(shipACargo, Steel)} steel plates; none were expected");

                // The cargo ship docks and unloads: its delivery wakes the welder ship's exchange, well before the 30-second sweep.
                forB.Connect();
                // Within eight seconds, against a sweep every 30: the wake, not a sweep, most likely did it. The cargo ship's
                // conveyors join first, then it unloads, then the welder ship's exchange wakes.
                for (var waited = 0; waited < 8 && DockedExchangeGameTest.Amount(shipACargo, Steel) < 300; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("open: the waiting ship gets what arrives",
                    DockedExchangeGameTest.Amount(shipACargo, Steel) == 300 && DockedExchangeGameTest.Amount(shipBCargo, Steel) == 0 && StationCargo(station) == 200,
                    $"the welder ship holds {DockedExchangeGameTest.Amount(shipACargo, Steel)} steel plates, the cargo ship {DockedExchangeGameTest.Amount(shipBCargo, Steel)} "
                    + $"and the station {StationCargo(station)}; 300, 0 and 200 were expected");
            }
            finally
            {
                shipA?.Close();
                shipB?.Close();
                station?.Close();
            }
        }

        /// <summary>Two ships at a station whose two connectors share one setup group offering a total of 300 steel plates: the two get 300 between them, not 300 each.</summary>
        public IEnumerator<int> RunSharedTotal()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            if (_connectorType == null)
            {
                _report.Fail("shared total: mod found", "the mod's ConnectorBlock is not loaded");
                yield break;
            }

            var at = Station + new Vector3D(0, 0, 200);
            var station = PlaceStation(at);
            var shipA = DockedExchangeGameTest.Place("Ship A", at + new Vector3D(0, 0, -2.5), Vector3.Backward, false);
            var shipB = DockedExchangeGameTest.Place("Ship B", at + new Vector3D(5, 0, -2.5), Vector3.Backward, false);
            try
            {
                if (station == null || shipA == null || shipB == null)
                {
                    _report.Fail("shared total: grids placed", "the station or a ship was not placed");
                    yield break;
                }

                yield return 6 * GameTestTime.PerSecond;
                var stationConnectors = new List<IMyShipConnector>();
                var blocks = new List<IMySlimBlock>();
                station.GetBlocks(blocks, slim => slim.FatBlock is IMyShipConnector);
                foreach (var slim in blocks)
                    stationConnectors.Add((IMyShipConnector)slim.FatBlock);
                var shipAConnector = DockedExchangeGameTest.Find<IMyShipConnector>(shipA);
                var shipBConnector = DockedExchangeGameTest.Find<IMyShipConnector>(shipB);
                var shipACargo = DockedExchangeGameTest.Find<IMyCargoContainer>(shipA);
                var shipBCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(shipB);
                if (stationConnectors.Count != 2 || shipAConnector == null || shipBConnector == null || shipACargo == null || shipBCargo == null)
                {
                    _report.Fail("shared total: blocks found", $"the station has {stationConnectors.Count} connectors, 2 expected, or a ship's block is missing");
                    yield break;
                }

                // Set up through one of the station's connectors only: the other, in the same Default group, shares it.
                SetUp(stationConnectors[0], "offer Total 300 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipAConnector, "request Stock 1000 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipBConnector, "request Stock 1000 MyObjectBuilder_Component/SteelPlate\n");
                DockedExchangeGameTest.Add(DockedExchangeGameTest.Find<IMyCargoContainer>(station), Steel, 1000);
                foreach (var connector in stationConnectors)
                    connector.Connect();
                for (var waited = 0; waited < 15 && DockedExchangeGameTest.Amount(shipACargo, Steel) + DockedExchangeGameTest.Amount(shipBCargo, Steel) < 300; waited++)
                    yield return GameTestTime.PerSecond;
                yield return 3 * GameTestTime.PerSecond;
                var moved = DockedExchangeGameTest.Amount(shipACargo, Steel) + DockedExchangeGameTest.Amount(shipBCargo, Steel);
                _report.Check("shared total: a group's total counts down once for all its connectors", moved == 300 && StationCargo(station) == 700,
                    $"the two ships hold {moved} steel plates between them and the station {StationCargo(station)}; 300 and 700 were expected");
            }
            finally
            {
                shipA?.Close();
                shipB?.Close();
                station?.Close();
            }
        }

        /// <summary>
        ///     A ship docked to a station by two connector pairs at once, whose lists would send steel round through the two: to
        ///     the ship by one pair and back by the other. Steel moves neither way; iron, on no loop, still moves.
        /// </summary>
        public IEnumerator<int> RunLoop()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            if (_connectorType == null)
            {
                _report.Fail("loop: mod found", "the mod's ConnectorBlock is not loaded");
                yield break;
            }
            var at = Station + new Vector3D(0, 0, 100);
            var station = PlaceStation(at);
            var ship = PlaceTwoConnectorShip(at + new Vector3D(0, 0, -2.5));
            try
            {
                if (station == null || ship == null)
                {
                    _report.Fail("loop: grids placed", "the station or the ship was not placed");
                    yield break;
                }

                yield return 6 * GameTestTime.PerSecond;
                var stationConnectors = Connectors(station);
                var shipConnectors = Connectors(ship);
                if (stationConnectors.Count != 2 || shipConnectors.Count != 2)
                {
                    _report.Fail("loop: blocks found", $"{stationConnectors.Count} station and {shipConnectors.Count} ship connectors; 2 and 2 expected");
                    yield break;
                }

                // Pair one: the station's connector at its origin and the ship's at its own. Pair two: the other two.
                var s1 = stationConnectors.Find(c => c.Position == Vector3I.Zero);
                var s2 = stationConnectors.Find(c => c != s1);
                var a1 = shipConnectors.Find(c => c.Position == Vector3I.Zero);
                var a2 = shipConnectors.Find(c => c != a1);
                // Station to ship by pair one, ship to station by pair two: steel would go round for as long as they stay docked.
                SetUp(s1, "offer Stock 100 MyObjectBuilder_Component/SteelPlate\noffer None 0 MyObjectBuilder_Ingot/Iron\n");
                SetUp(a1, "request Stock 500 MyObjectBuilder_Component/SteelPlate\nrequest None 0 MyObjectBuilder_Ingot/Iron\n");
                // Each construct's second connector in a setup group of its own: by default a construct's connectors share one setup.
                SetUp(a2, "group Second\noffer None 0 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(s2, "group Second\nrequest None 0 MyObjectBuilder_Component/SteelPlate\n");
                DockedExchangeGameTest.Add(DockedExchangeGameTest.Find<IMyCargoContainer>(station), Steel, 1000);
                DockedExchangeGameTest.Add(DockedExchangeGameTest.Find<IMyCargoContainer>(station), Iron, 40);
                s1.Connect();
                s2.Connect();
                yield return 10 * GameTestTime.PerSecond;
                var steelOnShip = Held(ship, Steel);
                var ironOnShip = Held(ship, Iron);
                _report.Check("loop: two pairs between two constructs pass nothing round", s1.Status == ConnectorStatus.Connected && s2.Status == ConnectorStatus.Connected
                        && steelOnShip == 0 && Held(station, Steel) == 1000 && ironOnShip == 40,
                    $"the pairs are {s1.Status} and {s2.Status}; the ship holds {steelOnShip} steel plates and {ironOnShip} iron ingots, the station "
                    + $"{Held(station, Steel)} steel plates; 0, 40 and 1000 were expected");
            }
            finally
            {
                ship?.Close();
                station?.Close();
            }
        }

        static readonly IngameItemType Iron = IngameItemType.MakeIngot("Iron");

        static List<IMyShipConnector> Connectors(IMyCubeGrid grid)
        {
            var found = new List<IMyShipConnector>();
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks, slim => slim.FatBlock is IMyShipConnector);
            foreach (var slim in blocks)
                found.Add((IMyShipConnector)slim.FatBlock);
            return found;
        }

        // What the grid's cargo containers hold of type.
        static double Held(IMyCubeGrid grid, IngameItemType type)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks, slim => slim.FatBlock is IMyCargoContainer);
            double held = 0;
            foreach (var slim in blocks)
                held += DockedExchangeGameTest.Amount(slim.FatBlock, type);
            return held;
        }

        // A ship facing the station: two connectors two cells apart, which face the station's two, a small cargo container behind
        // each joined by a conveyor tube, and a battery. Facing backward, the ship's own x runs the other way, so its second
        // connector sits at -2.
        static IMyCubeGrid PlaceTwoConnectorShip(Vector3D position)
        {
            var owner = MyAPIGateway.Session.Player?.IdentityId ?? 0;
            var grid = new MyObjectBuilder_CubeGrid
            {
                DisplayName = "Two Connector Ship",
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = false,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(position, Vector3.Backward, Vector3.Up),
                CubeBlocks = new List<MyObjectBuilder_CubeBlock>
                {
                    new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(0, 0, 0), CustomName = "Ship Connector One", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(-2, 0, 0), CustomName = "Ship Connector Two", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(0, 0, 1), CustomName = "Ship Cargo One", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_Conveyor { SubtypeName = "LargeBlockConveyor", Min = new SerializableVector3I(-1, 0, 1), Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(-2, 0, 1), CustomName = "Ship Cargo Two", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_BatteryBlock { SubtypeName = "LargeBlockBatteryBlock", Min = new SerializableVector3I(0, 1, 1), CustomName = "Ship Battery", Owner = owner, BuiltBy = owner, CurrentStoredPower = 3f, Enabled = true }
                }
            };
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }

        // The steel plates held in the station's cargo containers.
        static double StationCargo(IMyCubeGrid station)
        {
            var blocks = new List<IMySlimBlock>();
            station.GetBlocks(blocks, slim => slim.FatBlock is IMyCargoContainer);
            double held = 0;
            foreach (var slim in blocks)
                held += DockedExchangeGameTest.Amount(slim.FatBlock, Steel);
            return held;
        }

        // A static station: two connectors facing forward, two cells apart, a small cargo container behind each, a conveyor
        // tube between the two containers, and a charged battery above the first.
        static IMyCubeGrid PlaceStation(Vector3D at)
        {
            var owner = MyAPIGateway.Session.Player?.IdentityId ?? 0;
            var grid = new MyObjectBuilder_CubeGrid
            {
                DisplayName = "Exchange Station",
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(at, Vector3.Forward, Vector3.Up),
                CubeBlocks = new List<MyObjectBuilder_CubeBlock>
                {
                    new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(0, 0, 0), CustomName = "Station Connector A", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(2, 0, 0), CustomName = "Station Connector B", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(0, 0, 1), CustomName = "Station Cargo A", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_Conveyor { SubtypeName = "LargeBlockConveyor", Min = new SerializableVector3I(1, 0, 1), Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(2, 0, 1), CustomName = "Station Cargo B", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_BatteryBlock { SubtypeName = "LargeBlockBatteryBlock", Min = new SerializableVector3I(0, 1, 1), CustomName = "Station Battery", Owner = owner, BuiltBy = owner, CurrentStoredPower = 3f, Enabled = true }
                }
            };
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }

        // The connector's setup, in the test notation.
        void SetUp(IMyShipConnector block, string text)
        {
            dynamic connector = _connectorType.GetMethod("Of", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { block });
            connector.ReadStorage();
            SetupNotation.Apply((object)connector, text);
        }
    }
}
