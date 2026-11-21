using Lumel.Input;
using Lumel.Images;
using Lumel;
using Lumel.Controls;
using Lumel.Layout;
using Lumel.Text;

namespace SprocketConnector.SetupScreen
{
    public partial class EntryRow : HStack
    {
        // How wide the limit's drop-down and the amount's box are, in UI units.
        const float LimitWidth = 136f;
        const float AmountWidth = 80f;

        /// <summary>How large an item's icon is in the list, in UI units.</summary>
        public const float IconSize = 32f;

        // How large a mark is drawn in an icon's slot, in UI units, as a whole kind's is.
        const float MarkSize = 24f;

        // The unit's room, kept on every row, empty or not, so the rows' controls line up.
        const float UnitWidth = 16f;

        DropDown _limit;
        DropDownItem _none;
        DropDownItem _stock;
        DropDownItem _total;
        NumberBox _amount;
        Label _unit;
        Button _remove;

        /// <summary>Builds the row on one line: the icon and name, the limit, its amount where it has one with the unit, and removing it.</summary>
        void CreateView(IImageSource icon, string mark, string name, bool isOffer, bool isAllExcept, bool isGas)
        {
            Base.Spacing = 8f;
            Children.Add(icon != null
                ? (Element)new Image { Source = icon, Placement = FixedSize.Size(IconSize, IconSize) }
                : new Glyph { Symbol = mark, Base = { Font = Symbols.Font, FontSize = MarkSize }, Placement = FixedSize.Size(IconSize, IconSize) });
            Children.Add(new Label { Text = name, Placement = Flex.Grow });
            Children.Add(new DropDown
            {
                Placement = FixedSize.Width(LimitWidth),
                Items =
                {
                    new DropDownItem
                    {
                        Text = Texts.Get(isAllExcept ? "SprocketConnector.Limit.None" : "SprocketConnector.Limit.All"),
                        Tip = new Tip(Texts.Get(isAllExcept
                            ? isOffer ? "SprocketConnector.Limit.OfferNoneTip" : "SprocketConnector.Limit.RequestNoneTip"
                            : isOffer ? "SprocketConnector.Limit.OfferAllTip" : "SprocketConnector.Limit.RequestAllTip"))
                    }.As(out _none),
                    new DropDownItem
                    {
                        Text = Texts.Get(isOffer ? "SprocketConnector.Limit.HoldBack" : "SprocketConnector.Limit.Stock"),
                        Tip = new Tip(Texts.Get(isOffer ? "SprocketConnector.Limit.HoldBackTip" : "SprocketConnector.Limit.StockTip"))
                    }.As(out _stock)
                }
            }.As(out _limit));
            // A total counts what is let through, and an all-except list names what is held back: it has no total.
            if (!isAllExcept)
                _limit.Items.Add(new DropDownItem
                {
                    Text = Texts.Get("SprocketConnector.Limit.Total"),
                    Tip = new Tip(Texts.Get(isOffer ? "SprocketConnector.Limit.OfferTotalTip" : "SprocketConnector.Limit.RequestTotalTip"))
                }.As(out _total));
            // The amount's slot keeps its width when the box is hidden, so the rows' controls line up.
            Children.Add(new HStack
            {
                Placement = FixedSize.Width(AmountWidth + 8f + UnitWidth),
                Base = { Spacing = 8f },
                Children =
                {
                    new NumberBox { Placement = FixedSize.Width(AmountWidth), Minimum = 0 }.As(out _amount),
                    new Label { Placement = FixedSize.Width(UnitWidth) }.As(out _unit)
                }
            });
            Children.Add(RemoveButton(null).As(out _remove));
        }

        /// <summary>Returns a button that removes an entry when pressed, running <paramref name="remove" />.</summary>
        public static Button RemoveButton(RelayCommand remove) => new Button
        {
            Style = Styles.IconButton,
            Command = remove,
            Tip = new Tip(Texts.Get("SprocketConnector.Setup.Remove")),
            Content = new Glyph { Symbol = Symbols.Delete, Base = { Font = Symbols.Font, FontSize = 20f }, Placement = FixedSize.Size(20f, 20f) }
        };
    }
}