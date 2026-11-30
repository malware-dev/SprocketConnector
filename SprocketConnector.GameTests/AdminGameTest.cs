using System.Collections.Generic;
using System.Reflection;
using Mal.SeScenario.GameTests;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces.Terminal;
using VRage.Game.ModAPI;
using VRageMath;

namespace SprocketConnector.GameTests
{
    /// <summary>
    ///     The admin window, as a player with creative tools on uses it: the connector's Admin button shows only with creative
    ///     tools on, opens the window, the server's stats reach it each second, and a budget asked for takes effect at once, is
    ///     kept within its bounds and is written to the world's ConnectorExchange.ini.
    /// </summary>
    /// <remarks>Runs in the client of a world the player hosts, where the server's side and the window are on one machine.</remarks>
    public sealed class AdminGameTest
    {
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly Vector3D Station = new Vector3D(0, 60, 1800);

        readonly GameTestReport _report;

        /// <summary>Creates the test that writes to <paramref name="report" />.</summary>
        public AdminGameTest(GameTestReport report)
        {
            _report = report;
        }

        /// <summary>Places a connector, presses its Admin button and checks the window and the budget.</summary>
        public IEnumerator<int> Run()
        {
            var sessionType = ModTypes.Find("SprocketConnector.ConnectorSession");
            var settingsType = ModTypes.Find("SprocketConnector.Moving.MovingSettings");
            var session = sessionType?.GetProperty("Instance").GetValue(null);
            if (session == null || settingsType == null)
            {
                _report.Fail("admin: mod found", "the mod's session is not running");
                yield break;
            }

            var grid = DockedExchangeGameTest.Place("Admin Station", Station, Vector3.Forward, true);
            var connector = DockedExchangeGameTest.Find<IMyShipConnector>(grid);
            yield return 2 * GameTestTime.PerSecond;
            var controls = new List<IMyTerminalControl>();
            MyAPIGateway.TerminalControls.GetControls<IMyShipConnector>(out controls);
            var button = controls.Find(each => each.Id == "ConnectorExchange_Admin") as IMyTerminalControlButton;
            if (button == null)
            {
                _report.Fail("admin: the button is added", "the connector has no ConnectorExchange_Admin control");
                yield break;
            }

            var game = MyAPIGateway.Session;
            _report.Note($"admin: the player ranks {game.PromoteLevel}, creative mode {game.CreativeMode}, creative tools {game.EnableCopyPaste}");
            var wasCreativeTools = game.EnableCopyPaste;
            var jobs = sessionType.GetProperty("Jobs").GetValue(session);
            var budgetBefore = (double)jobs.GetType().GetProperty("MillisecondsPerTick").GetValue(jobs);
            var desk = sessionType.GetField("_admin", Hidden).GetValue(session);
            try
            {
                if (!game.CreativeMode && game.PromoteLevel >= MyPromoteLevel.Admin)
                {
                    CreativeTools(false);
                    yield return 1;
                    _report.Check("admin: hidden without creative tools", !button.Visible(connector), "the button shows with creative tools off");
                }

                CreativeTools(true);
                yield return 1;
                _report.Check("admin: shown with creative tools on", button.Visible(connector), "the button is hidden with creative tools on");

                button.Action(connector);
                yield return 3 * GameTestTime.PerSecond;
                var window = sessionType.GetField("_adminWindow", Hidden).GetValue(session);
                if (window == null)
                {
                    _report.Fail("admin: the button opens the window", "no admin window is open after pressing the button");
                    yield break;
                }

                var update = Text(window, "_update");
                _report.Check("admin: the server's stats reach the window", update != null && update.Contains("ms"), $"the time taken reads \"{update}\"");
                _report.Note($"admin: {update}; budget used up {Text(window, "_limited")}; transfers {Text(window, "_transfers")}; docked {Text(window, "_pairs")}");

                desk.GetType().GetMethod("AskBudget").Invoke(desk, new object[] { 0.5 });
                yield return 1;
                var budget = (double)jobs.GetType().GetProperty("MillisecondsPerTick").GetValue(jobs);
                _report.Check("admin: a budget asked for takes effect at once", budget == 0.5, $"moving may take {budget} ms a tick; 0.5 expected");
                var file = ReadSettings(settingsType);
                _report.Check("admin: the budget is written to the world", file != null && file.Contains("millisecondsPerTick=0.5"),
                    $"ConnectorExchange.ini reads: {file}");
                yield return 2 * GameTestTime.PerSecond;
                var box = window.GetType().GetField("_budget", Hidden).GetValue(window);
                var shown = (double)box.GetType().GetProperty("Value").GetValue(box);
                _report.Check("admin: the window shows the budget the server holds", shown == 0.5, $"the box holds {shown}; 0.5 expected");

                desk.GetType().GetMethod("AskBudget").Invoke(desk, new object[] { 100.0 });
                yield return 1;
                budget = (double)jobs.GetType().GetProperty("MillisecondsPerTick").GetValue(jobs);
                _report.Check("admin: a budget is kept within its bounds", budget == 16, $"moving may take {budget} ms a tick after asking for 100; 16 expected");

                window.GetType().GetMethod("Close").Invoke(window, null);
                yield return 1;
                _report.Check("admin: the window closes", sessionType.GetField("_adminWindow", Hidden).GetValue(session) == null, "the session still holds the window");
            }
            finally
            {
                CreativeTools(wasCreativeTools);
                desk.GetType().GetMethod("AskBudget").Invoke(desk, new object[] { budgetBefore });
                grid.Close();
            }
        }

        // Turns the player's creative tools on or off, as the admin menu does; the mod API only reads them.
        static void CreativeTools(bool on) =>
            Sandbox.Game.World.MySession.Static.EnableCreativeTools(MyAPIGateway.Multiplayer.MyId, on);

        static string Text(object window, string field)
        {
            var label = window.GetType().GetField(field, Hidden).GetValue(window);
            return label?.GetType().GetProperty("Text").GetValue(label) as string;
        }

        static string ReadSettings(System.Type settingsType)
        {
            if (!MyAPIGateway.Utilities.FileExistsInWorldStorage("ConnectorExchange.ini", settingsType))
                return null;
            using (var reader = MyAPIGateway.Utilities.ReadFileInWorldStorage("ConnectorExchange.ini", settingsType))
                return reader.ReadToEnd();
        }
    }
}
