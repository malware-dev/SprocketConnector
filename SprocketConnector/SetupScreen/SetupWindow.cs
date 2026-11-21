using System;
using System.Collections.Generic;
using Lumel.Input;
using Lumel.Screens;
using SprocketConnector.Setup;

namespace SprocketConnector.SetupScreen
{
    /// <summary>The window that edits a connector's transfer setup: a tab for its offers and one for its requests.</summary>
    public partial class SetupWindow
    {
        readonly Workspace _workspace;
        readonly ItemCatalog _catalog;
        bool _isEdited;
        ItemPicker _picker;

        /// <summary>
        ///     Opens the window, titled <paramref name="title" />, in <paramref name="workspace" /> over <paramref name="draft" />;
        ///     <paramref name="edited" /> runs once the window closes, however it closes, where anything was edited.
        /// </summary>
        /// <remarks>
        ///     The window edits <paramref name="draft" /> alone, a copy of the connector's setup, and nothing is sent while it
        ///     is open: the setup reaches the connector and the other machines once, as it closes. <paramref name="isEdited" /> opens it over a draft edited already, which is sent on closing even with nothing
        ///     changed meanwhile.
        /// </remarks>
        public SetupWindow(Workspace workspace, ItemCatalog catalog, string title, ConnectorSetup draft, Action edited, bool isEdited = false)
        {
            _workspace = workspace;
            _catalog = catalog;
            _isEdited = isEdited;
            Action changed = () => _isEdited = true;
            CreateView(
                title,
                new ListColumn(draft.Offers, catalog, true, changed, Pick),
                new ListColumn(draft.Requests, catalog, false, changed, Pick));
            _close.Command = new RelayCommand(Close);
            Closed += reason =>
            {
                if (_picker != null && _picker.IsOpen)
                    _picker.Close();
                if (_isEdited)
                    edited();
            };
            _workspace.Open(this, dimsWorld: true);
        }

        // The picker belongs to this window: it closes with it, as what it adds goes into this window's draft.
        void Pick(TransferList list, Action<IReadOnlyList<TransferEntry>> picked)
        {
            // One picker at a time: an earlier one still open goes, so none is left behind when the window closes.
            if (_picker != null && _picker.IsOpen)
                _picker.Close();
            _picker = new ItemPicker(_workspace, _catalog, list, picked);
            _workspace.Open(_picker);
        }
    }
}
