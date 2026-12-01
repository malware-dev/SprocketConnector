using System;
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
using ConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     Hydrogen moves between two docked constructs' tanks as their connectors' lists say, at the game's own pace, and never
    ///     out of a tank switched off or stockpiling. What no harness can show: that setting a tank's level from the server
    ///     behaves as the mod assumes, and that a tank's own inventory reaching the connector is how gas reaches it.
    /// </summary>
    /// <remarks>
    ///     A static station and a free ship are placed facing each other, each a connector, a small cargo container behind it,
    ///     a battery above that and a small hydrogen tank (a million litres) below it. First, with no setups, it notes whether
    ///     the game itself moves any gas across the lock.
    /// </remarks>
    public sealed class GasExchangeGameTest
    {
        static readonly Vector3D Station = new Vector3D(0, 60, 400);
        const double Capacity = 1000000;

        readonly GameTestReport _report;
        Type _connectorType;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public GasExchangeGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Places the two constructs, locks them, and checks what gas moves.</summary>
        public IEnumerator<int> Run()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            if (_connectorType == null)
            {
                _report.Fail("gas: mod found", "the mod's ConnectorBlock is not loaded");
                yield break;
            }

            var station = Place("Gas Station", Station, Vector3.Forward, true, 1);
            var ship = Place("Gas Ship", Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false, 0);
            try
            {
                yield return 6 * GameTestTime.PerSecond;
                var stationConnector = DockedExchangeGameTest.Find<IMyShipConnector>(station);
                var shipConnector = DockedExchangeGameTest.Find<IMyShipConnector>(ship);
                var stationTank = DockedExchangeGameTest.Find<IMyGasTank>(station);
                var shipTank = DockedExchangeGameTest.Find<IMyGasTank>(ship);
                var joined = stationTank.GetInventory().IsConnectedTo(stationConnector.GetInventory()) && shipTank.GetInventory().IsConnectedTo(shipConnector.GetInventory());
                _report.Check("gas: each tank reaches its own connector", joined,
                    $"station tank {Held(stationTank):0} L, working {stationTank.IsWorking}; ship tank {Held(shipTank):0} L, working {shipTank.IsWorking}");
                if (!joined)
                    yield break;

                // No setups: whatever moves is the game's own doing.
                stationConnector.Connect();
                yield return 6 * GameTestTime.PerSecond;
                _report.Check("gas: connectors locked", stationConnector.Status == ConnectorStatus.Connected, $"the station's connector is {stationConnector.Status}");
                _report.Note($"gas: with no setups, after 6 s docked the station tank holds {Held(stationTank):0} L and the ship's {Held(shipTank):0} L");
                stationConnector.Disconnect();
                Level(stationTank, 1);
                Level(shipTank, 0);
                yield return GameTestTime.PerSecond;

                // The station gives all its hydrogen, the ship wants a full tank: it fills at 5% of its capacity a second.
                SetUp(stationConnector, "offer None 0 MyObjectBuilder_GasProperties/Hydrogen\n");
                SetUp(shipConnector, "request Stock 100 MyObjectBuilder_GasProperties/Hydrogen\n");
                stationConnector.Connect();
                for (var waited = 0; waited < 4 && Held(shipTank) <= 0; waited++)
                    yield return GameTestTime.PerSecond;
                var startedAt = Held(shipTank);
                var playedAt = MyAPIGateway.Session.ElapsedPlayTime;
                var framedAt = MyAPIGateway.Session.GameplayFrameCounter;
                var clockAt = DateTime.UtcNow;
                yield return 4 * GameTestTime.PerSecond;
                var inFour = Held(shipTank) - startedAt;
                _report.Note($"gas: the 4 s wait took {(MyAPIGateway.Session.ElapsedPlayTime - playedAt).TotalSeconds:0.00} s of game time, "
                    + $"{MyAPIGateway.Session.GameplayFrameCounter - framedAt} frames and {(DateTime.UtcNow - clockAt).TotalSeconds:0.00} s of the clock");
                _report.Check("gas: a tank fills at the game's pace", inFour > 0.1 * Capacity && inFour < 0.3 * Capacity,
                    $"the ship's tank took {inFour:0} L in 4 s; about {0.2 * Capacity:0} expected, 5% of its capacity a second");
                for (var waited = 0; waited < 30 && Held(shipTank) < Capacity * 0.999; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("gas: the ship's tank fills and the station's empties, litre for litre",
                    Held(shipTank) >= Capacity * 0.999 && Math.Abs(Held(stationTank) + Held(shipTank) - Capacity) < Capacity * 0.001,
                    $"the station tank holds {Held(stationTank):0} L and the ship's {Held(shipTank):0} L; 0 and {Capacity:0} expected");

                // A stockpiling tank fills but never gives, nor does one switched off.
                stationConnector.Disconnect();
                Level(stationTank, 1);
                Level(shipTank, 0);
                stationTank.Stockpile = true;
                yield return GameTestTime.PerSecond;
                stationConnector.Connect();
                yield return 6 * GameTestTime.PerSecond;
                _report.Check("gas: a stockpiling tank gives nothing", Held(shipTank) < Capacity * 0.001,
                    $"the ship's tank holds {Held(shipTank):0} L from a stockpiling station tank; none expected");
                stationConnector.Disconnect();
                stationTank.Stockpile = false;
                stationTank.Enabled = false;
                Level(shipTank, 0);
                yield return GameTestTime.PerSecond;
                stationConnector.Connect();
                yield return 6 * GameTestTime.PerSecond;
                _report.Check("gas: a tank switched off gives nothing", Held(shipTank) < Capacity * 0.001,
                    $"the ship's tank holds {Held(shipTank):0} L from a station tank switched off; none expected");
                stationTank.Enabled = true;

                // A total of 100000 litres, pulled against a request for all: exactly that moves, and the total goes.
                stationConnector.Disconnect();
                Level(stationTank, 1);
                Level(shipTank, 0);
                SetUp(stationConnector, "offer Total 100000 MyObjectBuilder_GasProperties/Hydrogen\n");
                SetUp(shipConnector, "request None 0 MyObjectBuilder_GasProperties/Hydrogen\n");
                yield return GameTestTime.PerSecond;
                stationConnector.Connect();
                for (var waited = 0; waited < 15 && Held(shipTank) < 99999; waited++)
                    yield return GameTestTime.PerSecond;
                yield return 2 * GameTestTime.PerSecond;
                int left = SetupNotation.CountEntries(Connector(stationConnector).Setup);
                _report.Check("gas: a total in litres counts down and goes", Math.Abs(Held(shipTank) - 100000) < 2 && left == 0,
                    $"the ship's tank holds {Held(shipTank):0} L; 100000 expected, and the station's setup holds {left} entries, none expected");
            }
            finally
            {
                ship?.Close();
                station?.Close();
            }
        }

        static double Held(IMyGasTank tank) => tank.FilledRatio * tank.Capacity;

        static void Level(IMyGasTank tank, double ratio) => tank.ChangeFilledRatio(ratio, true);

        // A grid of a connector at its origin, a small cargo container behind it, a charged battery above that and a small
        // hydrogen tank below it, filled to filledRatio, owned by the player.
        internal static IMyCubeGrid Place(string name, Vector3D position, Vector3 forward, bool isStatic, float filledRatio)
        {
            var owner = MyAPIGateway.Session.Player?.IdentityId ?? 0;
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
                    new MyObjectBuilder_BatteryBlock { SubtypeName = "LargeBlockBatteryBlock", Min = new SerializableVector3I(0, 1, 1), CustomName = name + " Battery", Owner = owner, BuiltBy = owner, CurrentStoredPower = 3f, Enabled = true },
                    new MyObjectBuilder_OxygenTank { SubtypeName = "LargeHydrogenTankSmall", Min = new SerializableVector3I(0, -2, 1), CustomName = name + " Tank", Owner = owner, BuiltBy = owner, FilledRatio = filledRatio, Enabled = true }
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
