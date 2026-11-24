using Lumel;
using Lumel.Controls;
using Lumel.Images;
using Lumel.Input;
using Lumel.Layout;
using Lumel.Text;
using Lumel.Viewing;
using Lumel.Windows;

namespace SprocketConnector.SetupScreen
{
    public partial class ItemPicker : Window
    {
        SearchBox _search;
        VStack _results;
        Button _add;
        Button _cancel;

        /// <summary>Builds the window: the search box, the matching items and gases under their kinds, and adding the ticked ones or cancelling.</summary>
        void CreateView()
        {
            IsModal = true;
            Placement = FixedSize.Size(480f, 640f);
            // As the setup window: the fill follows the game's interface background opacity.
            Base.FollowsUserBackgroundOpacity = true;
            Content = new VStack
            {
                Base = { Padding = new Thickness(12f), Spacing = 8f },
                Children =
                {
                    new Label { Text = Texts.Get("SprocketConnector.Picker.Title") },
                    new SearchBox { Hint = Texts.Get("SprocketConnector.Picker.Search") }.As(out _search),
                    new ScrollView { Placement = Flex.Grow, Content = new VStack().As(out _results) },
                    new HStack
                    {
                        Align = Align.Right,
                        Base = { Spacing = 8f },
                        Children =
                        {
                            new Button { Text = Texts.Get("SprocketConnector.Picker.Add") }.As(out _add),
                            new Button { Text = Texts.Get("SprocketConnector.Picker.Cancel") }.As(out _cancel)
                        }
                    }
                }
            };
        }
    }
}
