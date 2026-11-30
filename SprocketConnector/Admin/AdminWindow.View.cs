using Lumel;
using Lumel.Controls;
using Lumel.Images;
using Lumel.Layout;
using Lumel.Styling;
using Lumel.Text;
using Lumel.Windows;
using SprocketConnector.Moving;
using SprocketConnector.SetupScreen;

namespace SprocketConnector.Admin
{
    public partial class AdminWindow : Window
    {
        // How large the close cross is, in UI units, as the setup window's.
        const float CloseSize = 32f;

        Glyph _close;
        NumberBox _budget;
        Label _update;
        Label _limited;
        Label _transfers;
        Label _pairs;

        /// <summary>Builds the window: its title with the close cross, the moving budget, and the readings of the last second.</summary>
        void CreateView()
        {
            Placement = FixedSize.Width(560f);
            // The window's fill follows the game's interface background opacity, as the game's own screens do.
            Base.FollowsUserBackgroundOpacity = true;
            var waiting = Texts.Get("SprocketConnector.Admin.Waiting");
            Content = new VStack
            {
                Base = { Padding = new Thickness(12f), Spacing = 12f },
                Children =
                {
                    new HStack
                    {
                        Base = { Spacing = 8f },
                        Children =
                        {
                            new Label { Text = Texts.Get("SprocketConnector.Admin.Title"), Placement = Flex.Grow },
                            new Glyph
                            {
                                Style = Styles.Icon,
                                Symbol = Symbols.Close,
                                Tip = new Tip(Texts.Get("SprocketConnector.Setup.Close")),
                                Placement = FixedSize.Size(CloseSize, CloseSize)
                            }.As(out _close)
                        }
                    },
                    new HStack
                    {
                        Base = { Spacing = 8f },
                        Children =
                        {
                            new Label { Text = Texts.Get("SprocketConnector.Admin.Budget"), Placement = Flex.Grow },
                            new NumberBox
                            {
                                Minimum = MovingSettings.LeastMillisecondsPerTick,
                                Maximum = MovingSettings.MostMillisecondsPerTick,
                                SmallChange = 0.1,
                                FormatString = "0.0# 'ms'",
                                Widest = "16.00",
                                Tip = new Tip(Texts.Get("SprocketConnector.Admin.BudgetTip"))
                            }.As(out _budget)
                        }
                    },
                    new Label { Text = Texts.Get("SprocketConnector.Admin.BudgetNote"), TextWrapping = TextWrapping.Wrap, Base = { Color = GameColors.Muted } },
                    new Label { Text = Texts.Get("SprocketConnector.Admin.LastSecond") },
                    new Grid
                    {
                        Base = { ColumnSpacing = 12f, RowSpacing = 8f },
                        Columns = { GridLength.Auto, GridLength.Flex(1) },
                        Cells =
                        {
                            [0, 0] = new Label { Text = Texts.Get("SprocketConnector.Admin.Update"), Tip = new Tip(Texts.Get("SprocketConnector.Admin.UpdateTip")) },
                            [0, 1] = new Label { Text = waiting }.As(out _update),
                            [1, 0] = new Label { Text = Texts.Get("SprocketConnector.Admin.Limited"), Tip = new Tip(Texts.Get("SprocketConnector.Admin.LimitedTip")) },
                            [1, 1] = new Label { Text = waiting }.As(out _limited),
                            [2, 0] = new Label { Text = Texts.Get("SprocketConnector.Admin.Transfers"), Tip = new Tip(Texts.Get("SprocketConnector.Admin.TransfersTip")) },
                            [2, 1] = new Label { Text = waiting }.As(out _transfers),
                            [3, 0] = new Label { Text = Texts.Get("SprocketConnector.Admin.Pairs") },
                            [3, 1] = new Label { Text = waiting }.As(out _pairs)
                        }
                    }
                }
            };
        }
    }
}
