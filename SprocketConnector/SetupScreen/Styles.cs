using Lumel;
using Lumel.Controls;
using Lumel.Images;
using Lumel.Layout;
using Lumel.Styling;
using VRageMath;

namespace SprocketConnector.SetupScreen
{
    /// <summary>The setup screen's own looks, laid over the game theme's.</summary>
    public static class Styles
    {
        /// <summary>A mark that is pressed, such as the window's close cross: quiet at rest, lit and brought to full ink while hovered or focused, as Sprocket's are.</summary>
        public static readonly IStyle<Glyph> Icon = new GlyphStyle
        {
            Base = { Font = Symbols.Font, FontSize = 20f, Tint = GameColors.Muted },
            PointerOver = { Background = GameColors.PanelHot, Tint = GameColors.Ink },
            [State.FocusVisible] = { Background = GameColors.PanelHot, Tint = GameColors.Ink },
            Disabled = { Tint = GameColors.Dim }
        };

        /// <summary>A button that is only its mark, such as removing an entry: no box or edge at rest, lit behind its mark while hovered or focused.</summary>
        public static readonly IStyle<Button> IconButton = new ButtonStyle(GameTheme.Button)
        {
            Base = { Background = Color.Transparent, Border = Color.Transparent, Padding = new Thickness(6f) },
            PointerOver = { Background = GameColors.PanelHot, Border = Color.Transparent },
            [State.FocusVisible] = { Background = GameColors.PanelHot, Border = Color.Transparent }
        };

        /// <summary>A row of the picker: no box or edge at rest, lit while hovered or focused.</summary>
        public static readonly IStyle<Stack> PickerRow = new StackStyle
        {
            Base = { Padding = new Thickness(0f, 0f, 12f, 0f) },
            PointerOver = { Background = GameColors.PanelHot },
            [State.FocusVisible] = { Background = GameColors.PanelHot }
        };    }
}
