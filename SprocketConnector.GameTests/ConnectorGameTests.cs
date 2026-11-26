using System.Collections.Generic;
using Mal.SeScenario.GameTests;

namespace SprocketConnector.GameTests
{
    /// <summary>The plugin that runs Sprocket Connector's game tests, in the order they are listed.</summary>
    /// <remarks>
    ///     Run with -Reload, which sets SE_GAMETEST_SAVE for the first pass: that pass also leaves a move under way for the
    ///     save, and the second, in phase "reload", checks it goes on.
    /// </remarks>
    public sealed class ConnectorGameTests : GameTestPlugin
    {
        /// <inheritdoc />
        protected override IEnumerator<int> Run(GameTestRun run)
        {
            // The thumbnail's picture, only when asked for: it checks nothing.
            if (GameTestRun.Variable("ONLY") == "thumbnail")
            {
                var thumbnail = new ThumbnailGameTest(run).Run();
                while (thumbnail.MoveNext())
                    yield return thumbnail.Current;
                yield break;
            }

            // The worst case's costs, only when asked for: a run of its own, minutes long.
            if (GameTestRun.Variable("ONLY") == "performance")
            {
                var performance = new PerformanceGameTest(run.Report).Run();
                while (performance.MoveNext())
                    yield return performance.Current;
                yield break;
            }

            var saved = new SavedMoveGameTest(run.Report);
            if (run.Phase == "reload")
            {
                var reloaded = saved.AfterReload();
                while (reloaded.MoveNext())
                    yield return reloaded.Current;
                yield break;
            }

            var exchange = new DockedExchangeGameTest(run.Report).Run();
            while (exchange.MoveNext())
                yield return exchange.Current;
            var open = new OpenExchangeGameTest(run.Report).Run();
            while (open.MoveNext())
                yield return open.Current;
            var loop = new OpenExchangeGameTest(run.Report).RunLoop();
            while (loop.MoveNext())
                yield return loop.Current;
            var shared = new OpenExchangeGameTest(run.Report).RunSharedTotal();
            while (shared.MoveNext())
                yield return shared.Current;
            if (GameTestRun.Variable("SAVE") == null)
                yield break;
            var beforeSave = saved.BeforeSave();
            while (beforeSave.MoveNext())
                yield return beforeSave.Current;
        }
    }
}
