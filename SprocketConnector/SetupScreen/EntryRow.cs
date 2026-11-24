using System;
using Lumel.Controls;
using Lumel.Images;
using Lumel.Input;
using SprocketConnector.Setup;

namespace SprocketConnector.SetupScreen
{
    /// <summary>One entry of an offer or request list on the setup screen, on one line: its name, its limit and amount, and removing it.</summary>
    public partial class EntryRow
    {
        readonly TransferEntry _entry;
        readonly Action _changed;
        readonly bool _isGas;
        readonly bool _isCounted;
        bool _isShowing;

        /// <summary>
        ///     Initializes the row for <paramref name="entry" />, shown as <paramref name="name" /> beside <paramref name="icon" />
        ///     or, where it is null, <paramref name="mark" /> in Maltek Symbols, measured as a gas where <paramref name="isGas" /> and in whole numbers where
        ///     <paramref name="isCounted" />, of an offer list where <paramref name="isOffer" />, else of a request list, which
        ///     moves all except as it limits where <paramref name="isAllExcept" />; <paramref name="changed" /> runs after each
        ///     edit, and <paramref name="removed" /> when the entry is removed.
        /// </summary>
        public EntryRow(TransferEntry entry, string name, IImageSource icon, string mark, bool isGas, bool isCounted, bool isOffer, bool isAllExcept, Action changed,
            Action<TransferEntry> removed)
        {
            _entry = entry;
            _changed = changed;
            _isGas = isGas;
            _isCounted = isCounted;
            CreateView(icon, mark, name, isOffer, isAllExcept, isGas);
            _limit.Chosen = entry.Limit == EntryLimit.Stock ? _stock : entry.Limit == EntryLimit.Total ? _total : _none;
            ShowAmount();
            _limit.ChoiceChanged += Choose;
            _amount.ValueChanged += Amend;
            _remove.Command = new RelayCommand(() => removed(entry));
        }

        // The amount's meaning changes with the limit, a percentage or litres for a gas, so a new limit starts afresh.
        void Choose()
        {
            // No choice at all is None: an all-except list has no total, and its _total is null.
            var limit = _limit.Chosen == null ? EntryLimit.None : _limit.Chosen == _stock ? EntryLimit.Stock : _limit.Chosen == _total ? EntryLimit.Total : EntryLimit.None;
            if (limit == _entry.Limit)
                return;
            _entry.Limit = limit;
            // A total starts at one, the least that moves anything: at zero it would be finished before it began.
            _entry.Amount = limit == EntryLimit.Total ? 1 : 0;
            ShowAmount();
            _changed();
        }

        void Amend()
        {
            if (_isShowing || _entry.Limit == EntryLimit.None || _entry.Amount == _amount.Value)
                return;
            _entry.Amount = _amount.Value;
            _changed();
        }

        // The bounds first, then the value, so the box never clamps the entry's amount to the bounds of the limit before;
        // and the box's own change while it is set here is no edit of the player's.
        void ShowAmount()
        {
            var limit = _entry.Limit;
            _isShowing = true;
            _amount.IsVisible = limit != EntryLimit.None;
            _amount.Maximum = _isGas && limit == EntryLimit.Stock ? 100 : (double?)null;
            // A total of zero is finished before it begins: the least is one counted item, or the least an ore or ingot moves.
            _amount.Minimum = limit != EntryLimit.Total ? 0 : _isCounted || _isGas ? 1 : ConnectorSetup.LeastAmount;
            _amount.IsInteger = limit == EntryLimit.Total ? _isCounted || _isGas : _isCounted && !_isGas;
            _amount.Value = _entry.Amount;
            _unit.Text = !_isGas || limit == EntryLimit.None ? "" : limit == EntryLimit.Stock ? "%" : "L";
            _isShowing = false;
        }
    }
}
