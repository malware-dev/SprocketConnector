using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    ///     The worst case: many ships docked at once at one large base with a great many inventories and items of every kind
    ///     spread all over them. What the moving costs a tick as they dock, while they sit idle, and while all of them move
    ///     together. The mod's own counts and the time of its update are read and reported, and the costs the design promises
    ///     are checked by those counts.
    /// </summary>
    /// <remarks>
    ///     Run on its own, with SE_GAMETEST_ONLY=performance; SE_GAMETEST_PAIRS sets how many ships dock (40 by default),
    ///     SE_GAMETEST_ROWS and SE_GAMETEST_LAYERS how deep and high the base's block of cargo containers is behind its row of
    ///     connectors (5 and 4), and SE_GAMETEST_IDLE how many seconds the ships sit idle (60). Every container holds a little
    ///     steel and a few of every ore, ingot and component type in turn. Each ship requests a stock of 200 steel plates and
    ///     offers all its iron ingots; the station offers all its steel and requests all iron. Times depend on the machine.
    /// </remarks>
    public sealed class PerformanceGameTest
    {
        static readonly Vector3D Station = new Vector3D(0, 60, 1200);
        static readonly IngameItemType Steel = IngameItemType.MakeComponent("SteelPlate");
        static readonly IngameItemType Iron = IngameItemType.MakeIngot("Iron");

        // How long a record waits between sweeps when idle: MoveJob's sweep period.
        const int SweepSeconds = 30;

        readonly GameTestReport _report;
        Type _connectorType;
        dynamic _counts;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public PerformanceGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Places the station and the ships, docks them all, lets them sit, has them all move at once, and undocks them.</summary>
        public IEnumerator<int> Run()
        {
            _connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            var sessionType = ModTypes.Find("SprocketConnector.ConnectorSession");
            if (_connectorType == null || sessionType == null)
            {
                _report.Fail("performance: mod found", "the mod's ConnectorBlock or ConnectorSession is not loaded");
                yield break;
            }

            dynamic session = sessionType.GetProperty("Instance").GetValue(null);
            _counts = session.Jobs.Counts;
            var pairs = Number("PAIRS", 40);
            var idleSeconds = Number("IDLE", 60);
            var rows = Number("ROWS", 5);
            var layers = Number("LAYERS", 4);

            var station = PlaceStation(pairs, rows, layers);
            var ships = new List<IMyCubeGrid>();
            try
            {
                for (var i = 0; i < pairs; i++)
                    ships.Add(DockedExchangeGameTest.Place("Ship " + (i + 1), Station + new Vector3D(5 * i, 0, -2.5), Vector3.Backward, false));
                if (station == null || ships.Contains(null))
                {
                    _report.Fail("performance: grids placed", "the station or a ship was not placed");
                    yield break;
                }

                yield return 6 * GameTestTime.PerSecond;
                var stationConnectors = Blocks<IMyShipConnector>(station);
                var stationCargo = Blocks<IMyCargoContainer>(station);
                var shipConnectors = new List<IMyShipConnector>();
                var shipCargo = new List<IMyCargoContainer>();
                foreach (var ship in ships)
                {
                    shipConnectors.Add(DockedExchangeGameTest.Find<IMyShipConnector>(ship));
                    shipCargo.Add(DockedExchangeGameTest.Find<IMyCargoContainer>(ship));
                }

                var containers = 2 * pairs * rows * layers;
                if (stationConnectors.Count != pairs || stationCargo.Count != containers || shipConnectors.Contains(null) || shipCargo.Contains(null))
                {
                    _report.Fail("performance: blocks found", $"the station has {stationConnectors.Count} connectors and {stationCargo.Count} cargo containers, {pairs} and {containers} expected, or a ship's block is missing");
                    yield break;
                }

                foreach (var connector in stationConnectors)
                    SetUp(connector, "offer None 0 MyObjectBuilder_Component/SteelPlate\nrequest None 0 MyObjectBuilder_Ingot/Iron\n");
                foreach (var connector in shipConnectors)
                    SetUp(connector, "request Stock 200 MyObjectBuilder_Component/SteelPlate\noffer None 0 MyObjectBuilder_Ingot/Iron\n");
                // Steel for every ship twice over and items of every kind, spread over all the station's containers.
                var kinds = ItemTypes();
                var stacks = 0;
                for (var i = 0; i < stationCargo.Count; i++)
                {
                    DockedExchangeGameTest.Add(stationCargo[i], Steel, Math.Max(1, 2 * 200 * pairs / stationCargo.Count + 1));
                    stacks++;
                    for (var k = 0; k < ItemsPerContainer && kinds.Count > 0; k++)
                    {
                        Add(stationCargo[i], kinds[(i * ItemsPerContainer + k) % kinds.Count], 5);
                        stacks++;
                    }
                }
                foreach (var cargo in shipCargo)
                    DockedExchangeGameTest.Add(cargo, Iron, 100);
                yield return GameTestTime.PerSecond;
                _report.Note($"performance: {pairs} ships placed at one station of {stationCargo.Count} cargo containers holding {stacks} stacks of {kinds.Count + 1} item types, "
                    + "the station's connectors sharing one setup group");

                // Every ship docks in the same tick.
                var docking = Take();
                var clock = Stopwatch.StartNew();
                foreach (var connector in stationConnectors)
                    connector.Connect();
                yield return GameTestTime.PerSecond;
                var locked = stationConnectors.FindAll(c => c.Status == ConnectorStatus.Connected).Count;
                _report.Check("performance: every ship locked", locked == pairs, $"{locked} of {pairs} station connectors are locked");
                for (var waited = 0; waited < 120 && !AllServed(shipCargo); waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("performance: every ship got its steel and gave its iron as it docked", AllServed(shipCargo), Served(shipCargo));
                Report("docking", docking, Take(), clock.Elapsed);

                // Idle: nothing to move. Each record sweeps once in 30 seconds, and nothing else runs.
                var idle = Take();
                clock.Restart();
                yield return idleSeconds * GameTestTime.PerSecond;
                var idleEnd = Take();
                Report("idle", idle, idleEnd, clock.Elapsed);
                var records = 2 * pairs;
                var sweeps = idleSeconds / SweepSeconds + 1;
                var plans = idleEnd.Plans - idle.Plans;
                _report.Check("performance: idle records move nothing", idleEnd.Transfers == idle.Transfers,
                    $"{idleEnd.Transfers - idle.Transfers} transfers were tried while idle; none expected");
                _report.Check("performance: idle records plan only at their sweeps", plans <= records * sweeps,
                    $"{plans} plans in {idleSeconds} seconds by {records} records; at most {records * sweeps} expected, one a record a sweep");
                // A pass over every record each tick would be records times ticks; a sweep is a few steps a record.
                var steps = idleEnd.Steps - idle.Steps;
                _report.Check("performance: idle records are visited only when due", steps <= 10L * records * sweeps,
                    $"{steps} steps in {idleSeconds} seconds by {records} records; at most {10L * records * sweeps} expected, against {(long)records * idleSeconds * 60} for one a record a tick");

                // Busy: every ship has used its steel and mined more iron, and its pilot presses Pull and Push at once.
                foreach (var cargo in shipCargo)
                {
                    cargo.GetInventory().RemoveItemsOfType((MyFixedPoint)DockedExchangeGameTest.Amount(cargo, Steel), (MyDefinitionId)Steel);
                    DockedExchangeGameTest.Add(cargo, Iron, 100);
                }

                var busy = Take();
                clock.Restart();
                foreach (var connector in shipConnectors)
                {
                    connector.GetActionWithName("ConnectorExchange_Pull")?.Apply(connector);
                    connector.GetActionWithName("ConnectorExchange_Push")?.Apply(connector);
                }

                for (var waited = 0; waited < 120 && !AllServed(shipCargo); waited++)
                    yield return GameTestTime.PerSecond;
                _report.Check("performance: every ship pressed got its steel and gave its iron", AllServed(shipCargo), Served(shipCargo));
                var busyEnd = Take();
                Report("busy", busy, busyEnd, clock.Elapsed);
                // The tick's work stops after 1 ms, the world's default (MovingSettings); a step begun runs to its end.
                var busyMs = (busyEnd.UpdateTicks - busy.UpdateTicks) * 1000.0 / Stopwatch.Frequency / Math.Max(1, busyEnd.Updates - busy.Updates);
                _report.Check("performance: moving keeps to its budget", busyMs <= 2,
                    $"the mod's update took {busyMs:0.000} ms a tick on average while every ship moved; at most 2 expected");

                // Every ship undocks in the same tick.
                var undocking = Take();
                clock.Restart();
                foreach (var connector in stationConnectors)
                    connector.Disconnect();
                yield return 3 * GameTestTime.PerSecond;
                Report("undocking", undocking, Take(), clock.Elapsed);
            }
            finally
            {
                foreach (var ship in ships)
                    ship?.Close();
                station?.Close();
            }
        }

        // How many item types besides steel each of the station's containers holds.
        const int ItemsPerContainer = 6;

        // Every ore, ingot and component the game spawns, steel plates aside.
        static List<MyDefinitionId> ItemTypes()
        {
            var types = new List<MyDefinitionId>();
            foreach (var item in Sandbox.Definitions.MyDefinitionManager.Static.GetPhysicalItemDefinitions())
            {
                var type = item.Id.TypeId;
                if (item.Public && item.CanSpawnFromScreen && item.Id != (MyDefinitionId)Steel
                    && (type == typeof(MyObjectBuilder_Ore) || type == typeof(MyObjectBuilder_Ingot) || type == typeof(MyObjectBuilder_Component)))
                    types.Add(item.Id);
            }

            return types;
        }

        static void Add(IMyCargoContainer cargo, MyDefinitionId what, int amount)
        {
            var content = (MyObjectBuilder_PhysicalObject)MyObjectBuilderSerializer.CreateNewObject(what);
            cargo.GetInventory().AddItems(amount, content);
        }

        static int Number(string name, int otherwise)
        {
            int number;
            return int.TryParse(GameTestRun.Variable(name), out number) && number > 0 ? number : otherwise;
        }

        // Every ship holds its 200 steel plates and no iron.
        static bool AllServed(List<IMyCargoContainer> shipCargo) =>
            shipCargo.TrueForAll(cargo => DockedExchangeGameTest.Amount(cargo, Steel) == 200 && DockedExchangeGameTest.Amount(cargo, Iron) == 0);

        static string Served(List<IMyCargoContainer> shipCargo)
        {
            var served = shipCargo.FindAll(cargo => DockedExchangeGameTest.Amount(cargo, Steel) == 200 && DockedExchangeGameTest.Amount(cargo, Iron) == 0).Count;
            var first = shipCargo.Find(cargo => DockedExchangeGameTest.Amount(cargo, Steel) != 200 || DockedExchangeGameTest.Amount(cargo, Iron) != 0);
            return $"{served} of {shipCargo.Count} ships hold 200 steel plates and no iron"
                + (first == null ? "" : $"; {first.CustomName} holds {DockedExchangeGameTest.Amount(first, Steel)} steel plates and {DockedExchangeGameTest.Amount(first, Iron)} iron ingots");
        }

        // The mod's counts now, the longest update set to time afresh from here.
        Reading Take()
        {
            var reading = new Reading
            {
                Steps = _counts.Steps,
                Plans = _counts.Plans,
                Listings = _counts.Listings,
                Walks = _counts.Walks,
                CountPasses = _counts.CountPasses,
                Transfers = _counts.Transfers,
                NetworkListings = _counts.NetworkListings,
                LoopSearches = _counts.LoopSearches,
                Updates = _counts.Updates,
                UpdateTicks = _counts.UpdateTicks,
                LongestUpdateTicks = _counts.LongestUpdateTicks,
                GroupsTicks = _counts.GroupsTicks,
                LongestGroupsTicks = _counts.LongestGroupsTicks,
                SyncTicks = _counts.SyncTicks,
                TransferTicks = _counts.TransferTicks,
                CountTicks = _counts.CountTicks,
                ListingTicks = _counts.ListingTicks,
                LongestTransferTicks = _counts.LongestTransferTicks,
                LongestStepTicks = _counts.LongestStepTicks
            };
            _counts.LongestTransferTicks = 0L;
            _counts.LongestStepTicks = 0L;
            _counts.LongestUpdateTicks = 0L;
            _counts.LongestGroupsTicks = 0L;
            return reading;
        }

        // What a phase cost, from the counts at its start and end.
        void Report(string phase, Reading start, Reading end, TimeSpan took)
        {
            var updates = end.Updates - start.Updates;
            var meanMs = updates > 0 ? (end.UpdateTicks - start.UpdateTicks) * 1000.0 / Stopwatch.Frequency / updates : 0;
            var longestMs = end.LongestUpdateTicks * 1000.0 / Stopwatch.Frequency;
            _report.Note($"performance, {phase}: {took.TotalSeconds:0.0} s, {updates} updates, the mod's update {meanMs:0.000} ms a tick on average and {longestMs:0.000} ms at most; "
                + $"{end.Steps - start.Steps} steps, {end.Plans - start.Plans} plans, {end.Listings - start.Listings} listings, {end.Walks - start.Walks} walks, {end.CountPasses - start.CountPasses} count passes, "
                + $"{end.Transfers - start.Transfers} transfers, {end.NetworkListings - start.NetworkListings} network listings, {end.LoopSearches - start.LoopSearches} loop searches; "
                + $"of the time, transfers {Ms(end.TransferTicks - start.TransferTicks)}, count passes {Ms(end.CountTicks - start.CountTicks)}, listings {Ms(end.ListingTicks - start.ListingTicks)}, "
                + $"sorting groups {Ms(end.GroupsTicks - start.GroupsTicks)} ({Ms(end.LongestGroupsTicks)} at most), telling players {Ms(end.SyncTicks - start.SyncTicks)}, all {Ms(end.UpdateTicks - start.UpdateTicks)}; the longest transfer {Ms(end.LongestTransferTicks)} and step {Ms(end.LongestStepTicks)}");
        }

        static string Ms(long ticks) => $"{ticks * 1000.0 / Stopwatch.Frequency:0.0} ms";

        static List<T> Blocks<T>(IMyCubeGrid grid) where T : class
        {
            var found = new List<T>();
            var blocks = new List<IMySlimBlock>();
            grid.GetBlocks(blocks, slim => slim.FatBlock is T);
            foreach (var slim in blocks)
                found.Add(slim.FatBlock as T);
            return found;
        }

        // A static station of count connectors facing forward, two cells apart, with a solid block of small cargo containers
        // behind them, rows deep and layers high, joined through their own conveyor ports, and a charged battery on top.
        static IMyCubeGrid PlaceStation(int count, int rows, int layers)
        {
            var owner = MyAPIGateway.Session.Player?.IdentityId ?? 0;
            var blocks = new List<MyObjectBuilder_CubeBlock>
            {
                new MyObjectBuilder_BatteryBlock { SubtypeName = "LargeBlockBatteryBlock", Min = new SerializableVector3I(0, layers, 1), CustomName = "Station Battery", Owner = owner, BuiltBy = owner, CurrentStoredPower = 3f, Enabled = true }
            };
            for (var i = 0; i < count; i++)
                blocks.Add(new MyObjectBuilder_ShipConnector { SubtypeName = "Connector", Min = new SerializableVector3I(2 * i, 0, 0), CustomName = "Station Connector " + (i + 1), Owner = owner, BuiltBy = owner });
            for (var x = 0; x < 2 * count; x++)
            {
                for (var z = 1; z <= rows; z++)
                {
                    for (var y = 0; y < layers; y++)
                        blocks.Add(new MyObjectBuilder_CargoContainer { SubtypeName = "LargeBlockSmallContainer", Min = new SerializableVector3I(x, y, z), CustomName = $"Station Cargo {x}.{y}.{z}", Owner = owner, BuiltBy = owner });
                }
            }

            var grid = new MyObjectBuilder_CubeGrid
            {
                DisplayName = "Busy Station",
                GridSizeEnum = MyCubeSize.Large,
                IsStatic = true,
                PersistentFlags = MyPersistentEntityFlags2.InScene,
                PositionAndOrientation = new MyPositionAndOrientation(Station, Vector3.Forward, Vector3.Up),
                CubeBlocks = blocks
            };
            MyAPIGateway.Entities.RemapObjectBuilder(grid);
            return (IMyCubeGrid)MyAPIGateway.Entities.CreateFromObjectBuilderAndAdd(grid);
        }

        // The connector's setup, in the test notation.
        void SetUp(IMyShipConnector block, string text)
        {
            dynamic connector = _connectorType.GetMethod("Of", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { block });
            connector.ReadStorage();
            SetupNotation.Apply((object)connector, text);
        }

        // The mod's counts at one moment.
        sealed class Reading
        {
            public long Steps;
            public long Plans;
            public long Listings;
            public long Walks;
            public long CountPasses;
            public long Transfers;
            public long NetworkListings;
            public long LoopSearches;
            public long Updates;
            public long UpdateTicks;
            public long LongestUpdateTicks;
            public long GroupsTicks;
            public long LongestGroupsTicks;
            public long SyncTicks;
            public long TransferTicks;
            public long CountTicks;
            public long ListingTicks;
            public long LongestTransferTicks;
            public long LongestStepTicks;
        }
    }
}
