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
using VRage.Game.ObjectBuilders.ComponentSystem;
using VRage.ObjectBuilders;
using VRage.Serialization;
using VRageMath;
using IngameItemType = VRage.Game.ModAPI.Ingame.MyItemType;
using ConnectorStatus = Sandbox.ModAPI.Ingame.MyShipConnectorStatus;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     The mod through Sprocket: a program on the station pushes as the station's connector docks, and shows how the push
    ///     ended on two lights. Docked with plates to move, Done comes on; with the station offering nothing, Failed does; with
    ///     the ship's cargo full, Done stays off while the push waits, and comes on once room is made.
    /// </summary>
    /// <remarks>
    ///     Needs Sprocket loaded (the world with Sprocket, -Only sprocket). Sprocket reads a program as its block comes into the
    ///     world, so the program is in the programmable block's object builder before the station is made (sprocket-main,
    ///     2026-11-29). Results show on blocks only: Sprocket has no entry point for a test to read its states from.
    /// </remarks>
    public sealed class SprocketGameTest
    {
        /// <summary>Sprocket's key for a construct's program in its block's storage (sprocket-main, 2026-11-29).</summary>
        static readonly Guid ProgramKey = new Guid("9F1E4A2C-7D53-4B18-9C6E-2A0D5F3B81E7");

        static readonly Vector3D Station = new Vector3D(0, 60, 700);
        static readonly IngameItemType Plate = IngameItemType.MakeComponent("SteelPlate");
        static readonly IngameItemType Stone = IngameItemType.MakeOre("Stone");

        // A kilogram of stone, in cubic meters, as the game's ore definition gives it (0.37 L).
        const double StoneVolume = 0.00037;

        readonly GameTestReport _report;
        Type _connectorType;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public SprocketGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Places the station with its program and the ship, and docks them three times over.</summary>
        public IEnumerator<int> Run()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            if (_connectorType == null)
            {
                _report.Fail("sprocket: mod found", "the mod's ConnectorBlock is not loaded");
                yield break;
            }

            var station = PlaceStation();
            var ship = DockedExchangeGameTest.Place("Sprocket Ship", Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false);
            try
            {
                yield return 8 * GameTestTime.PerSecond;
                var stationConnector = DockedExchangeGameTest.Find<IMyShipConnector>(station);
                var stationCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(station);
                var shipConnector = DockedExchangeGameTest.Find<IMyShipConnector>(ship);
                var shipCargo = DockedExchangeGameTest.Find<IMyCargoContainer>(ship);
                var done = Light(station, "Done");
                var failed = Light(station, "Failed");
                if (done == null || failed == null || DockedExchangeGameTest.Find<IMyProgrammableBlock>(station) == null)
                {
                    _report.Fail("sprocket: station whole", "a light or the programmable block is not on the station's grid");
                    yield break;
                }

                // Docked with plates to move: the docking starts the push, and its end turns Done on.
                DockedExchangeGameTest.Add(stationCargo, Plate, 100);
                SetUp(stationConnector, "manual\noffer None 0 MyObjectBuilder_Component/SteelPlate\n");
                SetUp(shipConnector, "manual\nrequest None 0 MyObjectBuilder_Component/SteelPlate\n");
                var watch = Dock(stationConnector, () => done.Enabled || failed.Enabled, 20);
                while (watch.MoveNext())
                    yield return watch.Current;
                _report.Check("sprocket: docking starts the push, and it completes", done.Enabled && !failed.Enabled
                        && DockedExchangeGameTest.Amount(shipCargo, Plate) == 100,
                    $"Done is {Said(done)}, Failed {Said(failed)}, and the ship holds {DockedExchangeGameTest.Amount(shipCargo, Plate)} plates; Done on and 100 expected");

                // The station offering nothing: the push fails, and the sequence's catch turns Failed on.
                watch = Undock(stationConnector, done, failed);
                while (watch.MoveNext())
                    yield return watch.Current;
                SetUp(stationConnector, "manual\n");
                watch = Dock(stationConnector, () => done.Enabled || failed.Enabled, 20);
                while (watch.MoveNext())
                    yield return watch.Current;
                _report.Check("sprocket: a push with nothing listed fails", failed.Enabled && !done.Enabled,
                    $"Failed is {Said(failed)} and Done {Said(done)}; Failed on expected");

                // The ship's cargo full: the push waits, stuck, and finishes once room is made.
                watch = Undock(stationConnector, done, failed);
                while (watch.MoveNext())
                    yield return watch.Current;
                shipCargo.GetInventory().Clear();
                DockedExchangeGameTest.Add(stationCargo, Plate, 100);
                // Exactly what fits: more than fits is dropped whole by adding items.
                var hold = shipCargo.GetInventory();
                DockedExchangeGameTest.Add(shipCargo, Stone, (int)((double)(hold.MaxVolume - hold.CurrentVolume) / StoneVolume) - 1);
                _report.Note($"sprocket: the ship's cargo holds {(double)hold.CurrentVolume * 1000:0} of {(double)hold.MaxVolume * 1000:0} L, {DockedExchangeGameTest.Amount(shipCargo, Stone):0} kg of stone");
                SetUp(stationConnector, "manual\noffer None 0 MyObjectBuilder_Component/SteelPlate\n");
                watch = Dock(stationConnector, () => done.Enabled || failed.Enabled, 15);
                while (watch.MoveNext())
                    yield return watch.Current;
                _report.Check("sprocket: a push with nowhere to go keeps waiting", !done.Enabled && !failed.Enabled
                        && stationConnector.Status == ConnectorStatus.Connected,
                    $"after 15 s docked with the ship full, Done is {Said(done)}, Failed {Said(failed)}, and the ship holds {DockedExchangeGameTest.Amount(shipCargo, Plate)} plates; both off and none expected");

                shipCargo.GetInventory().Clear();
                for (var waited = 0; waited < 30 && !done.Enabled && !failed.Enabled; waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("sprocket: given room, the waiting push completes", done.Enabled && !failed.Enabled
                        && DockedExchangeGameTest.Amount(shipCargo, Plate) == 100,
                    $"after room was made, Done is {Said(done)}, Failed {Said(failed)}, and the ship holds {DockedExchangeGameTest.Amount(shipCargo, Plate)} plates; Done on and 100 expected");
            }
            finally
            {
                ship?.Close();
                station?.Close();
            }
        }

        // Locks the station's connector, and waits up to seconds for ended to hold.
        IEnumerator<int> Dock(IMyShipConnector connector, Func<bool> ended, int seconds)
        {
            connector.Connect();
            yield return GameTestTime.PerSecond;
            if (connector.Status != ConnectorStatus.Connected)
                _report.Note($"sprocket: the station's connector is {connector.Status} a second after Connect");
            for (var waited = 0; waited < seconds && !ended(); waited++)
                yield return GameTestTime.PerSecond;
        }

        // Unlocks, and switches both lights off for the next docking.
        IEnumerator<int> Undock(IMyShipConnector connector, IMyFunctionalBlock done, IMyFunctionalBlock failed)
        {
            connector.Disconnect();
            yield return 2 * GameTestTime.PerSecond;
            done.Enabled = false;
            failed.Enabled = false;
            yield return GameTestTime.PerSecond;
        }

        // The station: a connector at its origin, a small cargo container behind it, a charged battery above that, a programmable
        // block right of the cargo container holding the program, and the Done and Failed lights left of it and below it, off.
        IMyCubeGrid PlaceStation()
        {
            var owner = MyAPIGateway.Session.Player?.IdentityId ?? 0;
            const string name = "Sprocket Station";
            var connector = new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(0, 0, 0), CustomName = name + " Connector", Owner = owner, BuiltBy = owner };
            var done = new MyObjectBuilder_InteriorLight { SubtypeName = "SmallLight", Min = new SerializableVector3I(-1, 0, 1), CustomName = "Done", Owner = owner, BuiltBy = owner, Enabled = false };
            var failed = new MyObjectBuilder_InteriorLight { SubtypeName = "SmallLight", Min = new SerializableVector3I(0, -1, 1), CustomName = "Failed", Owner = owner, BuiltBy = owner, Enabled = false };
            var program = new MyObjectBuilder_MyProgrammableBlock { SubtypeName = "LargeProgrammableBlock", Min = new SerializableVector3I(1, 0, 1), CustomName = name + " Automation", Owner = owner, BuiltBy = owner, Enabled = true };
            var grid = new MyObjectBuilder_CubeGrid
            {
                DisplayName = name,
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(Station, Vector3.Forward, Vector3.Up),
                CubeBlocks = new List<MyObjectBuilder_CubeBlock>
                {
                    connector,
                    new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(0, 0, 1), CustomName = name + " Cargo", Owner = owner, BuiltBy = owner },
                    new MyObjectBuilder_BatteryBlock { SubtypeName = "LargeBlockBatteryBlock", Min = new SerializableVector3I(0, 1, 1), CustomName = name + " Battery", Owner = owner, BuiltBy = owner, CurrentStoredPower = 3f, Enabled = true },
                    program,
                    done,
                    failed
                }
            };
            // The ids first, as the program names its blocks by them.
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            var text = Program(Guid.NewGuid(), connector, done, failed);
            _report.Note("sprocket: the station's program is\n" + text);
            program.ComponentContainer = new MyObjectBuilder_ComponentContainer
            {
                Components = new List<MyObjectBuilder_ComponentContainer.ComponentData>
                {
                    new MyObjectBuilder_ComponentContainer.ComponentData
                    {
                        TypeId = "MyModStorageComponent",
                        Component = new MyObjectBuilder_ModStorageComponent
                        {
                            Storage = new SerializableDictionary<Guid, string> { Dictionary = new Dictionary<Guid, string> { { ProgramKey, text } } }
                        }
                    }
                }
            };
            return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }

        // The program sprocket-main wrote for this test (2026-11-29): docking runs the push, and its end lights Done, or Failed.
        static string Program(Guid system, MyObjectBuilder_CubeBlock dock, MyObjectBuilder_CubeBlock done, MyObjectBuilder_CubeBlock failed) =>
            "sprocket 3 alpha 4\n\n"
            // The file's lets come before its system, as Sprocket's reader requires.
            + Key("dock", "ShipConnector/Connector", dock, "Dock")
            + Key("done", "InteriorLight/SmallLight", done, "Done")
            + Key("failed", "InteriorLight/SmallLight", failed, "Failed")
            + "\n"
            + $"system \"{system}\" as Test.Exchange\n"
            + "{\n"
            + "    whenever malware.connector_exchange.docked on [ dock ] then run 1\n\n"
            + "    sequence 1 as Push {\n"
            + "        call malware.connector_exchange.push on [ dock ]\n"
            + "        await\n"
            + "        set sprocket.power on [ done ] to on\n"
            + "        catch {\n"
            + "            set sprocket.power on [ failed ] to on\n"
            + "        }\n"
            + "    }\n"
            + "}\n";

        // A block's key: its entity id, its cell and its name, tried in that order.
        static string Key(string name, string type, MyObjectBuilder_CubeBlock block, string blockName) =>
            $"let {name} = block '{type}' [ {block.EntityId}, [ ({block.Min.X} {block.Min.Y} {block.Min.Z}) ], \"{blockName}\" ]\n";

        static IMyFunctionalBlock Light(IMyCubeGrid grid, string name)
        {
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks, slim => (slim.FatBlock as IMyTerminalBlock)?.CustomName == name);
            return blocks.Select(slim => slim.FatBlock).OfType<IMyFunctionalBlock>().FirstOrDefault();
        }

        static string Said(IMyFunctionalBlock light) => light.Enabled ? "on" : "off";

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
