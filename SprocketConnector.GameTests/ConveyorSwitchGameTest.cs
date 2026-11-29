using System;
using System.Collections.Generic;
using System.Linq;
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
    ///     A block with "Use conveyor system" off is never taken from by a move, and is once switched on. What no harness can
    ///     show: that the game's own conveyor check lets such a block's items go, so the mod's own check is what holds them.
    /// </summary>
    /// <remarks>
    ///     A static station and a free ship are placed facing each other, each a connector, a small cargo container behind it
    ///     and a battery above that; the station also has small reactors on three sides of its cargo container, and the one whose
    ///     port meets the container's holds the uranium.
    /// </remarks>
    public sealed class ConveyorSwitchGameTest
    {
        static readonly Vector3D Station = new Vector3D(0, 60, 500);
        static readonly IngameItemType Uranium = IngameItemType.MakeIngot("Uranium");

        readonly GameTestReport _report;
        Type _connectorType;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public ConveyorSwitchGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Places the two constructs, locks them, and checks the reactor's uranium stays until its switch is on.</summary>
        public IEnumerator<int> Run()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            if (_connectorType == null)
            {
                _report.Fail("conveyor switch: mod found", "the mod's ConnectorBlock is not loaded");
                yield break;
            }

            var station = PlaceStation();
            var ship = DockedExchangeGameTest.Place("Switch Ship", Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false);
            try
            {
                yield return 6 * GameTestTime.PerSecond;
                var stationConnector = DockedExchangeGameTest.Find<IMyShipConnector>(station);
                // The reactor whose conveyor port meets the cargo container's: placed three ways round, as its ports are the model's.
                var reactors = new List<IMySlimBlock>();
                station.GetBlocks(reactors, slim => slim.FatBlock is IMyReactor);
                var reactor = reactors.Select(slim => (IMyReactor)slim.FatBlock).FirstOrDefault(each => each.GetInventory().IsConnectedTo(stationConnector.GetInventory()));
                if (reactor == null)
                {
                    _report.Fail("conveyor switch: a reactor reaches the station's connector", $"none of the {reactors.Count} reactors placed reaches it");
                    yield break;
                }

                _report.Note($"conveyor switch: {reactor.CustomName} reaches the station's connector");
                var shipCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(ship);
                var shipConnector = DockedExchangeGameTest.Find<IMyShipConnector>(ship);
                DockedExchangeGameTest.Add(reactor, Uranium, 10);
                reactor.UseConveyorSystem = false;

                SetUp(stationConnector, "offer None 0 MyObjectBuilder_Ingot/Uranium\n");
                SetUp(shipConnector, "request None 0 MyObjectBuilder_Ingot/Uranium\n");
                stationConnector.Connect();
                yield return 6 * GameTestTime.PerSecond;
                _report.Check("conveyor switch: connectors locked", stationConnector.Status == ConnectorStatus.Connected, $"the station's connector is {stationConnector.Status}");
                _report.Check("conveyor switch: nothing leaves a block with it off", DockedExchangeGameTest.Amount(shipCargo, Uranium) == 0,
                    $"the ship holds {DockedExchangeGameTest.Amount(shipCargo, Uranium)} uranium with the reactor's switch off; none expected");

                reactor.UseConveyorSystem = true;
                shipConnector.GetActionWithName("ConnectorExchange_Pull")?.Apply(shipConnector);
                for (var waited = 0; waited < 15 && DockedExchangeGameTest.Amount(shipCargo, Uranium) < 10; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("conveyor switch: switched on, it gives", DockedExchangeGameTest.Amount(shipCargo, Uranium) == 10,
                    $"the ship holds {DockedExchangeGameTest.Amount(shipCargo, Uranium)} uranium after the switch went on and a pull; 10 expected");
            }
            finally
            {
                ship?.Close();
                station?.Close();
            }
        }

        // The station: a connector at its origin, a small cargo container behind it, a charged battery above that and a small
        // reactor to either side of the cargo container and one below it, owned by the player.
        static IMyCubeGrid PlaceStation()
        {
            var owner = MyAPIGateway.Session.Player?.IdentityId ?? 0;
            const string name = "Switch Station";
            var grid = new MyObjectBuilder_CubeGrid
            {
                DisplayName = name,
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(Station, Vector3.Forward, Vector3.Up),
                CubeBlocks = new List<MyObjectBuilder_CubeBlock>
                {
                    new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(0, 0, 0), CustomName = name + " Connector", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(0, 0, 1), CustomName = name + " Cargo", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_BatteryBlock { SubtypeName = "LargeBlockBatteryBlock", Min = new SerializableVector3I(0, 1, 1), CustomName = name + " Battery", Owner = owner, BuiltBy = owner, CurrentStoredPower = 3f, Enabled = true },
                    new MyObjectBuilder_Reactor { SubtypeName = "LargeBlockSmallGenerator", Min = new SerializableVector3I(1, 0, 1), CustomName = name + " Reactor Right", Owner = owner, BuiltBy = owner, Enabled = false },
                    new MyObjectBuilder_Reactor { SubtypeName = "LargeBlockSmallGenerator", Min = new SerializableVector3I(-1, 0, 1), CustomName = name + " Reactor Left", Owner = owner, BuiltBy = owner, Enabled = false },
                    new MyObjectBuilder_Reactor { SubtypeName = "LargeBlockSmallGenerator", Min = new SerializableVector3I(0, -1, 1), CustomName = name + " Reactor Below", Owner = owner, BuiltBy = owner, Enabled = false }
                }
            };
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }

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
