using Lumel;
using Lumel.Controls;
using Lumel.Images;
using Lumel.Layout;
using Lumel.Text;
using Lumel.Windows;

namespace SprocketConnector.SetupScreen
{
    public partial class SetupWindow : Window
    {
        // How large the close cross is, in UI units.
        const float CloseSize = 32f;

        ListColumn _offers;
        ListColumn _requests;
        Glyph _close;

        /// <summary>Builds the window: its title with the close cross at its right end, then a tab for the offers and one for the requests.</summary>
        void CreateView(string title, ListColumn offers, ListColumn requests)
        {
            Placement = FixedSize.Size(720f, 720f);
            // The window's fill follows the game's interface background opacity, as the game's own screens do.
            Base.FollowsUserBackgroundOpacity = true;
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
                            new Label { Text = title, Placement = Flex.Grow },
                            new Glyph
                            {
                                Style = Styles.Icon,
                                Symbol = Symbols.Close,
                                Tip = new Tip(Texts.Get("SprocketConnector.Setup.Close")),
                                Placement = FixedSize.Size(CloseSize, CloseSize)
                            }.As(out _close)
                        }
                    },
                    new TabView
                    {
                        Placement = Flex.Grow,
                        Tabs =
                        {
                            new Tab { Header = Texts.Get("SprocketConnector.Setup.Offers"), Content = offers.As(out _offers) },
                            new Tab { Header = Texts.Get("SprocketConnector.Setup.Requests"), Content = requests.As(out _requests) }
                        }
                    }
                }
            };
        }
    }
}