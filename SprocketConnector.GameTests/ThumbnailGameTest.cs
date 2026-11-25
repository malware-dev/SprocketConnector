using System.Collections.Generic;
using System.Reflection;
using Mal.SeScenario.GameTests;
using Sandbox.ModAPI;
using VRageMath;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     Takes the picture the Workshop thumbnail is cut from: the setup screen, open over a ship docked at a station, with
    ///     the game's own item icons, which only the game draws.
    /// </summary>
    /// <remarks>In the client only, and only when the run asks for it with -Only thumbnail: it checks nothing of the mod.</remarks>
    public sealed class ThumbnailGameTest
    {
        static readonly Vector3D Station = new Vector3D(0, 60, 500);

        // A setup that shows what the mod does at a glance: whole kinds, hold backs, a total and a gas, sorted as the screen sorts.
        const string Offers = "offer None 0 kind:Ingot\n"
                              + "offer Stock 500 MyObjectBuilder_Component/SteelPlate\n"
                              + "offer Stock 200 MyObjectBuilder_Component/Construction\n"
                              + "offer Total 100 MyObjectBuilder_Component/Computer\n"
                              + "offer Stock 30 MyObjectBuilder_GasProperties/Hydrogen\n"
                              + "offer None 0 MyObjectBuilder_Ore/Iron\n"
                              + "offer Stock 50 MyObjectBuilder_Component/MetalGrid\n";

        readonly GameTestRun _run;

        /// <summary>Creates the test for <paramref name="run" />.</summary>
        public ThumbnailGameTest(GameTestRun run)
        {
            _run = run;
        }

        /// <summary>Docks the ship, opens the station connector's setup screen, and takes the picture.</summary>
        public IEnumerator<int> Run()
        {
            var connectorType = ModTypes.Find("SprocketConnector.ConnectorBlock");
            var sessionType = ModTypes.Find("SprocketConnector.ConnectorSession");
            if (connectorType == null || sessionType == null)
            {
                _run.Report.Fail("mod found", "the mod's ConnectorBlock or ConnectorSession is not loaded");
                yield break;
            }

            var station = DockedExchangeGameTest.Place("Station", Station, Vector3.Forward, true);
            var ship = DockedExchangeGameTest.Place("Ship", Station + new Vector3D(0, 0, -2.5), Vector3.Backward, false);
            try
            {
                yield return 6 * GameTestTime.PerSecond;
                var stationConnector = DockedExchangeGameTest.Find<IMyShipConnector>(station);
                stationConnector.CustomName = "Dock 3";
                stationConnector.Connect();
                dynamic connector = connectorType.GetMethod("Of", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { stationConnector });
                connector.ReadStorage();
                SetupNotation.Apply((object)connector, Offers);
                yield return GameTestTime.PerSecond;

                // The screen as the terminal button opens it, once the server lets it: here, the screen itself, below the hold.
                var session = sessionType.GetProperty("Instance").GetValue(null);
                sessionType.GetMethod("ShowSetup", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(session, new object[] { connector, null, null });
                yield return GameTestTime.PerSecond;

                // Close beside the docked pair, from a little above and along the ship, so a connector's yellow frame shows at the
                // window's left edge: an easter egg, not the subject. Aimed a little below where they meet, which lifts the frame.
                var junction = Station + new Vector3D(0, 0, -1.25);
                var picture = GameTestPicture.Take(_run, "setup-docked", junction + new Vector3D(-2.8, 1.4, -1.6), junction - new Vector3D(0, 0.9, 0));
                while (picture.MoveNext())
                    yield return picture.Current;
            }
            finally
            {
                ship?.Close();
                station?.Close();
            }
        }
    }
}
