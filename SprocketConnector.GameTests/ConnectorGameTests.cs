using System.Collections.Generic;
using Mal.SeScenario.GameTests;

namespace SprocketConnector.GameTests
{
    /// <summary>The plugin that runs Sprocket Connector's game tests, in the order they are listed.</summary>
    public sealed class ConnectorGameTests : GameTestPlugin
    {
        /// <inheritdoc />
        protected override IEnumerator<int> Run(GameTestRun run)
        {
            var exchange = new DockedExchangeGameTest(run.Report).Run();
            while (exchange.MoveNext())
                yield return exchange.Current;
        }
    }
}
