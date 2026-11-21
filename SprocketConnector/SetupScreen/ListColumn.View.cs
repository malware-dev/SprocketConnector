using Lumel.Images;
using Lumel.Input;
using Lumel.Text;
using Lumel;
using Lumel.Controls;
using Lumel.Layout;
using Lumel.Viewing;

namespace SprocketConnector.SetupScreen
{
    public partial class ListColumn : VStack
    {
        // How tall the line of the mode switch, the search and the add button is, in UI units: the button's height.
        const float SwitchLineHeight = 32f;

        // How large a whole kind's mark is drawn in its icon slot, in UI units.
        const float KindMarkSize = 24f;

        Switch _mode;
        SearchBox _search;
        VStack _entries;
        Button _add;

        /// <summary>Builds the page: the mode, only these or all except these, the search and the add button, then the entries in a scrolling list.</summary>
        void CreateView(bool isOffer)
        {
            Align = Align.Fill;
            Base.Padding = new Thickness(12f, 8f);
            Base.Spacing = 8f;
            Children.Add(new HStack
            {
                Placement = FixedSize.Height(SwitchLineHeight),
                Base = { Spacing = 16f },
                Children =
                {
                    new Switch
                    {
                        OffText = Texts.Get("SprocketConnector.Setup.OnlyThese"),
                        OnText = Texts.Get("SprocketConnector.Setup.AllExcept"),
                        Tip = new Tip(Texts.Get(isOffer ? "SprocketConnector.Setup.ModeOfferTip" : "SprocketConnector.Setup.ModeRequestTip"))
                    }.As(out _mode),
                    new SearchBox { Placement = Flex.Grow, Hint = Texts.Get("SprocketConnector.Setup.SearchList") }.As(out _search),
                    new Button { Text = Texts.Get("SprocketConnector.Setup.Add"), Tip = new Tip(Texts.Get("SprocketConnector.Setup.AddTip")) }.As(out _add)
                }
            });
            Children.Add(new ScrollView { Placement = Flex.Grow, Content = new VStack { Base = { Spacing = 4f } }.As(out _entries) });
        }

        // A kind the list names whole: its kind's mark in the items' icon slot, its name and removing it, with no limit, as a
        // kind moves all or nothing.
        static HStack KindRow(string mark, string name, RelayCommand remove) => new HStack
        {
            Base = { Spacing = 8f },
            Children =
            {
                new Glyph { Symbol = mark, Base = { Font = Symbols.Font, FontSize = KindMarkSize }, Placement = FixedSize.Size(EntryRow.IconSize, EntryRow.IconSize) },
                new Label { Text = name, Placement = Flex.Grow },
                EntryRow.RemoveButton(remove)
            }
        };
    }
}