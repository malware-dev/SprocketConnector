using System;
using System.Globalization;
using Lumel.Input;
using Lumel.Screens;
using SprocketConnector.Moving;

namespace SprocketConnector.Admin
{
    /// <summary>The window an admin changes the world's moving budget in, over what the mod costs the server, shown each second.</summary>
    public partial class AdminWindow
    {
        readonly Action<double> _askBudget;
        // The budget the server last told, NaN before it has.
        double _told = double.NaN;
        // The budget last asked for, kept in the box until the server tells it, NaN where none is on its way.
        double _asked = double.NaN;

        /// <summary>Opens the window in <paramref name="workspace" />; <paramref name="askBudget" /> asks the server for a moving budget the admin typed, as the box loses focus or the window closes.</summary>
        public AdminWindow(Workspace workspace, Action<double> askBudget)
        {
            _askBudget = askBudget;
            CreateView();
            _close.Command = new RelayCommand(Close);
            _budget.LostFocus += AskBudget;
            Closed += reason => AskBudget();
            workspace.Open(this, dimsWorld: true);
        }

        /// <summary>Shows <paramref name="stats" />, the server's of the last second.</summary>
        public void Show(AdminStats stats)
        {
            _told = stats.MillisecondsPerTick;
            if (_asked == _told)
                _asked = double.NaN;
            // The box is left as the admin has it while they type in it, or while a budget asked for is on its way.
            if (!_budget.IsFocused && double.IsNaN(_asked) && _budget.Value != _told)
                _budget.Value = _told;
            _update.Text = Texts.Get("SprocketConnector.Admin.UpdateReading")
                .Replace("{average}", Number(stats.AverageMilliseconds))
                .Replace("{longest}", Number(stats.LongestMilliseconds));
            _limited.Text = Texts.Get("SprocketConnector.Admin.LimitedReading")
                .Replace("{limited}", Count(stats.LimitedTicks))
                .Replace("{ticks}", Count(stats.Ticks));
            _transfers.Text = Count(stats.Transfers);
            _pairs.Text = Texts.Get("SprocketConnector.Admin.PairsReading")
                .Replace("{exchanging}", Count(stats.ExchangingPairs))
                .Replace("{pairs}", Count(stats.DockedPairs));
        }

        // Asks for the budget in the box, where it is a number and not the one the server holds or was last asked for.
        void AskBudget()
        {
            var asked = _budget.Value;
            if (double.IsNaN(asked))
                return;
            asked = MovingSettings.Bounded(asked);
            if (asked == _told || asked == _asked)
                return;
            _asked = asked;
            _askBudget(asked);
        }

        static string Number(float milliseconds) => milliseconds.ToString("0.00", CultureInfo.CurrentCulture);

        static string Count(int count) => count.ToString(CultureInfo.CurrentCulture);
    }
}
