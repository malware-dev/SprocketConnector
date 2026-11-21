using Lumel;
using Lumel.Controls;
using Lumel.Images;
using Lumel.Input;
using Lumel.Layout;
using Lumel.Styling;
using Lumel.Text;

namespace SprocketConnector.SetupScreen
{
    public partial class PickerRow : HStack
    {
        // How large the icon or mark beside the name is, in UI units.
        const float IconSize = 32f;

        // How large a kind's mark is drawn in its icon slot, in UI units.
        const float MarkSize = 24f;

        // How wide the strip at the row's head is, which the box fills.
        const float BoxStrip = 36f;

        // How far an item's row steps in under its kind's heading, in UI units.
        const float ItemIndent = 24f;

        // The room kept at the row's right end, as the row's style keeps it, since a row's own padding replaces the style's.
        const float RightGap = 12f;

        CheckBox _box;

        /// <summary>
        ///     Builds the row: the box, then <paramref name="icon" /> or, where it is null, <paramref name="mark" /> in Maltek
        ///     Symbols, then <paramref name="name" />, handed back as <paramref name="label" />; pressing the box runs <paramref name="tick" />.
        /// </summary>
        /// <remarks>
        ///     The box fills the strip at the row's head, down its whole height, so a press near the box is the box's and never
        ///     takes the row alone.
        /// </remarks>
        void CreateView(IImageSource icon, string mark, string name, ICommand tick, out Label label)
        {
            Style = Styles.PickerRow;
            Base.Spacing = 8f;
            Children.Add(new CheckBox
            {
                Command = tick,
                Placement = FixedSize.Width(BoxStrip),
                Align = Align.FillHeight,
                Base = { Padding = new Thickness(8f, 0f, 8f, 0f) }
            }.As(out _box));
            Children.Add(icon != null
                ? (Element)new Image { Source = icon, Placement = FixedSize.Size(IconSize, IconSize) }
                : new Glyph { Symbol = mark, Base = { Font = Symbols.Font, FontSize = MarkSize }, Placement = FixedSize.Size(IconSize, IconSize) });
            Children.Add(new Label { Text = name, Placement = Flex.Grow }.As(out label));
        }

        /// <summary>Returns a row for an item, with its icon or, where it has none, its mark, stepped in under its kind's heading.</summary>
        public static PickerRow ForItem(IImageSource icon, string mark, string name, ICommand tick)
        {
            var row = new PickerRow();
            Label label;
            row.CreateView(icon, mark, name, tick, out label);
            row.Base.Padding = new Thickness(ItemIndent, 0f, RightGap, 0f);
            return row;
        }

        /// <summary>Returns a row for a kind's heading, with its mark and its name in the accent colour, set apart from the kind above it.</summary>
        public static PickerRow ForKind(string mark, string name, ICommand tick)
        {
            var row = new PickerRow();
            Label label;
            row.CreateView(null, mark, name, tick, out label);
            row.Base.Padding = new Thickness(0f, 12f, RightGap, 0f);
            label.Base.Color = GameColors.Accent;
            return row;
        }
    }
}
