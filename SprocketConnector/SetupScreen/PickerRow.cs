using System;
using Lumel.Input;
using VRageMath;

namespace SprocketConnector.SetupScreen
{
    /// <summary>One row of the picker, an item or a kind's heading: a box at its head, then its icon or mark and its name.</summary>
    /// <remarks>Pressed as Sprocket's block picker is: the box takes it as well as the rest; the row takes it alone, with Ctrl as well, with Shift through.</remarks>
    public partial class PickerRow
    {
        HeldModifier _held;
        int _presses;

        /// <summary>Raised when the row is pressed, with what was held down and how many presses in quick succession it was.</summary>
        public event Action<HeldModifier, int> Picked;

        /// <summary>Whether the row is ticked, to be added.</summary>
        public bool IsTicked
        {
            get { return _box.IsChecked; }
            set { _box.IsChecked = value; }
        }

        /// <summary>Whether the row can be pressed; a row a ticked or held kind covers cannot.</summary>
        public bool IsPickable
        {
            get { return IsEnabled; }
            set
            {
                IsEnabled = value;
                _box.IsEnabled = value;
            }
        }

        /// <inheritdoc />
        protected override bool TakesPointer => IsPickable;

        /// <inheritdoc />
        protected override void OnPointerDown(Vector2 point, PointerButton button, int clickCount, bool shift, bool ctrl)
        {
            if (button != PointerButton.Left)
                return;
            _held = shift ? HeldModifier.Through : ctrl ? HeldModifier.Also : HeldModifier.Alone;
            _presses = clickCount;
        }

        /// <inheritdoc />
        protected override void OnPointerUp(Vector2 point, PointerButton button)
        {
            // A press on the box is the box's alone, which takes the row as well as the rest: the row does not take it again.
            if (button != PointerButton.Left || !IsPickable || !Holds(point) || _box.Holds(point))
                return;
            Picked?.Invoke(_held, _presses);
        }
    }
}
