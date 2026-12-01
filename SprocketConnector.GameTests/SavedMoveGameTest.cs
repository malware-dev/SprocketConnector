using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mal.SeScenario.GameTests;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;
using IngameItemType = VRage.Game.ModAPI.Ingame.MyItemType;
using ConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     A move under way as the world saves is taken up again once the saved world loads. What no harness can show: that the
    ///     carrier reaches the save and is found again, and that the connectors are still locked when the move resumes.
    /// </summary>
    /// <remarks>
    ///     Two passes, on a dedicated server run with -Reload, the one mode that reloads; there no player owns the grids, which
    ///     is enough, as the test is of saving, not of access. In the first, the ship pulls steel plates by a press while its
    ///     cargo container is full, so the move rests, and the world is saved with it under way. In the second, the cargo is
    ///     emptied and the plates must arrive with no press: without the saved move, a lock the game makes again as the world
    ///     loads starts nothing.
    /// </remarks>
    public sealed class SavedMoveGameTest
    {
        static readonly Vector3D Station = new Vector3D(0, 60, 400);
        static readonly IngameItemType Steel = IngameItemType.MakeComponent("SteelPlate");
        static readonly IngameItemType Stone = IngameItemType.MakeOre("Stone");
        const string StationName = "Saved Move Station";
        const string ShipName = "Saved Move Ship";

        readonly GameTestReport _report;
        Type _connectorType;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public SavedMoveGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Sets the resting move up, in the first pass.</summary>
        public IEnumerator<int> BeforeSave()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            if (_connectorType == null)
            {
                _report.Fail("mod found", "the mod's ConnectorBlock is not loaded");
                yield break;
            }

            var station = DockedExchangeGameTest.Place(StationName, Station, Vector3.Forward, true);
            var ship = DockedExchangeGameTest.Place(ShipName, Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false);
            // Left for the save only when everything before it passed: otherwise the reloaded pass would find half a setup.
            var isReady = false;
            try
            {
                if (station == null || ship == null)
                {
                    _report.Fail("saved: grids placed", "the station or the ship was not placed");
                    yield break;
                }

                yield return 6 * GameTestTime.PerSecond;
                var stationConnector = DockedExchangeGameTest.Find<IMyShipConnector>(station);
                var shipConnector = DockedExchangeGameTest.Find<IMyShipConnector>(ship);
                var shipCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(ship);
                var stationCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(station);
                var sessionType = ModTypes.Find("SprocketConnector.ConnectorSession");
                if (stationConnector == null || shipConnector == null || shipCargo == null || stationCargo == null || sessionType == null)
                {
                    _report.Fail("saved: blocks found", "a connector or a cargo container of the station or the ship is missing, or the mod's session");
                    yield break;
                }

                // Manual on both, so locking moves nothing by itself: only the press does.
                DockedExchangeGameTest.Add(stationCargo, Steel, 300);
                SetUp(stationConnector, "manual\noffer None 0 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipConnector, "manual\nrequest Stock 300 MyObjectBuilder_Component/SteelPlate\n");
                // Stone up to the cargo's capacity, which the world's inventory multiplier sets: the room left is less than a plate's.
                var hold = shipCargo.GetInventory();
                var stoneVolume = Sandbox.Definitions.MyDefinitionManager.Static.GetPhysicalItemDefinition((VRage.Game.MyDefinitionId)Stone).Volume;
                DockedExchangeGameTest.Add(shipCargo, Stone, (int)((double)(hold.MaxVolume - hold.CurrentVolume) / stoneVolume));
                _report.Note($"saved: the ship's cargo holds {(double)hold.CurrentVolume:0.000} of {(double)hold.MaxVolume:0.000} m3");
                stationConnector.Connect();
                yield return 2 * GameTestTime.PerSecond;
                var isLocked = stationConnector.Status == ConnectorStatus.Connected;
                _report.Check("saved: connectors locked", isLocked, $"the station's connector is {stationConnector.Status}");
                if (!isLocked)
                    yield break;

                shipConnector.GetActionWithName("ConnectorExchange_Pull")?.Apply(shipConnector);
                yield return 3 * GameTestTime.PerSecond;
                var isResting = DockedExchangeGameTest.Amount(shipCargo, Steel) == 0;
                _report.Check("saved: the pull rests on a full hold", isResting,
                    $"the ship holds {DockedExchangeGameTest.Amount(shipCargo, Steel)} steel plates before the save; none were expected");
                if (!isResting)
                    yield break;
                dynamic session = sessionType.GetProperty("Instance").GetValue(null);
                string saved = session.Jobs.Saved();
                // Only presses are saved, as protobuf in base64, so anything to save is the press.
                isReady = !string.IsNullOrEmpty(saved);
                _report.Check("saved: the move is under way as the world saves", isReady, $"the moves to save are \"{saved.Replace("\n", " | ")}\"");
            }
            finally
            {
                if (!isReady)
                {
                    ship?.Close();
                    station?.Close();
                }
            }
        }

        /// <summary>Checks the move goes on, in the pass on the reloaded world.</summary>
        public IEnumerator<int> AfterReload()
        {
            var station = GridNamed(StationName);
            var ship = GridNamed(ShipName);
            try
            {
                if (station == null || ship == null)
                {
                    _report.Fail("reloaded: grids found", "the saved station or ship is not in the reloaded world");
                    yield break;
                }

                var stationConnector = DockedExchangeGameTest.Find<IMyShipConnector>(station);
                var shipCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(ship);
                if (stationConnector == null || shipCargo == null)
                {
                    _report.Fail("reloaded: blocks found", "the saved station's connector or the ship's cargo container is not in the reloaded world");
                    yield break;
                }

                // Past the load window, the saved move is taken up: room is made after, which raises nothing the move hears.
                yield return 6 * GameTestTime.PerSecond;
                _report.Check("reloaded: connectors locked", stationConnector.Status == ConnectorStatus.Connected, $"the station's connector is {stationConnector.Status}");
                var hold = (IMyInventory)shipCargo.GetInventory();
                hold.RemoveItemsOfType(hold.GetItemAmount(Stone), (VRage.Game.MyDefinitionId)Stone);
                for (var waited = 0; waited < 25 && DockedExchangeGameTest.Amount(shipCargo, Steel) < 300; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("reloaded: the saved move goes on", DockedExchangeGameTest.Amount(shipCargo, Steel) == 300,
                    $"the ship holds {DockedExchangeGameTest.Amount(shipCargo, Steel)} steel plates after the reload, with no press; 300 were expected");
            }
            finally
            {
                ship?.Close();
                station?.Close();
            }
        }

        static IMyCubeGrid GridNamed(string name)
        {
            var found = new HashSet<IMyEntity>();
            MyAPIGateway.Entities.GetEntities(found, entity => entity is IMyCubeGrid && entity.DisplayName == name);
            return found.FirstOrDefault() as IMyCubeGrid;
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
