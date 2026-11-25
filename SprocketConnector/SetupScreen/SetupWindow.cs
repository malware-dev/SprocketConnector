using System;
using System.Collections.Generic;
using System.Globalization;
using Lumel.Input;
using Lumel.Screens;
using Lumel.Text;
using Lumel.Windows;
using SprocketConnector.Setup;

namespace SprocketConnector.SetupScreen
{
    /// <summary>The window that edits a connector's transfer setup: its setup group, then a tab for its offers and one for its requests.</summary>
    public partial class SetupWindow
    {
        readonly Workspace _workspace;
        readonly ItemCatalog _catalog;
        readonly ConnectorSetup _draft;
        readonly SetupView _view;
        readonly Action<string> _look;
        string _looking;
        int _members;
        bool _isEdited;
        bool _areListsEdited;
        ItemPicker _picker;
        MessageBox _question;

        /// <summary>
        ///     Opens the window, titled <paramref name="title" />, in <paramref name="workspace" /> over <paramref name="draft" />, the
        ///     lists of the group <paramref name="view" /> names; <paramref name="edited" /> runs once the window closes, however it
        ///     closes, where anything was edited. <paramref name="group" />, where given, is the group shown in place of the one
        ///     <paramref name="view" /> names.
        /// </summary>
        /// <remarks>
        ///     The window edits <paramref name="draft" /> alone, a copy of the group's lists, and nothing is sent while it is open:
        ///     the setup reaches the connector and the other machines once, as it closes. <paramref name="isEdited" /> opens it over
        ///     a draft edited already, which is sent on closing even with nothing changed meanwhile.
        /// </remarks>
        public SetupWindow(Workspace workspace, ItemCatalog catalog, string title, ConnectorSetup draft, SetupView view, Action<string> look, Action edited, bool isEdited = false, string group = null)
        {
            _workspace = workspace;
            _catalog = catalog;
            _draft = draft;
            _view = view;
            _look = look;
            _isEdited = isEdited;
            _areListsEdited = isEdited;
            Action changed = () =>
            {
                _isEdited = true;
                _areListsEdited = true;
            };
            CreateView(
                title,
                new ListColumn(draft.Offers, catalog, true, changed, Pick),
                new ListColumn(draft.Requests, catalog, false, changed, Pick));
            GroupName = GroupNames.Clean(group ?? view?.Group);
            var shown = view?.Find(GroupName);
            ShowGroup(GroupName, shown == null ? 1 : MembersWith(shown));
            _group.Committed += GroupCommitted;
            _close.Command = new RelayCommand(Close);
            Closed += reason =>
            {
                if (_picker != null && _picker.IsOpen)
                    _picker.Close();
                if (_question != null && _question.IsOpen)
                    _question.Close();
                if (_isEdited)
                    edited();
            };
            _workspace.Open(this, dimsWorld: true);
        }

        /// <summary>The setup group the connector is to be in as the window closes.</summary>
        public string GroupName { get; private set; }

        // Shows name as the group, the construct's groups to pick from, and how many connectors share it.
        void ShowGroup(string name, int members)
        {
            var names = new List<string>();
            if (_view?.Groups != null)
            {
                foreach (var group in _view.Groups)
                {
                    if (group != null)
                        names.Add(group.Name);
                }
            }

            if (names.Find(each => GroupNames.AreSame(each, GroupNames.Default)) == null)
                names.Insert(0, GroupNames.Default);
            _members = members;
            ShowGroup(name, names.ToArray(), members, _view?.Construct ?? "");
        }

        // A name typed or picked: the same group stays; another is asked of the server, which alone knows the construct's
        // groups as they are now, and the window waits for its answer.
        void GroupCommitted()
        {
            var name = GroupNames.Clean(_group.Text);
            if (GroupNames.AreSame(name, GroupName))
            {
                _looking = null;
                ShowGroup(GroupName, _members);
                return;
            }

            _looking = name;
            _shared.Text = Texts.Get("SprocketConnector.Setup.Looking");
            _look(name);
        }

        /// <summary>Takes the server's answer to the window's latest ask for the group named <paramref name="name" />: what it <paramref name="says" />, and <paramref name="group" /> where it was shown.</summary>
        /// <remarks>A group shown replaces the draft's lists with its own, asking first where the lists were edited; a new name keeps the draft's; otherwise the group stays as it was.</remarks>
        public void Answer(string name, GroupLookupSays says, GroupView group)
        {
            if (_looking == null || !GroupNames.AreSame(name, _looking))
                return;
            var looked = _looking;
            _looking = null;
            if (says == GroupLookupSays.New)
            {
                GroupName = looked;
                _isEdited = true;
                ShowGroup(looked, 1);
                return;
            }

            if (says != GroupLookupSays.Shown || group == null)
            {
                StayInGroup();
                return;
            }

            if (!_areListsEdited)
            {
                Join(group);
                return;
            }

            MessageBox question = null;
            _question = question = new MessageBox
            {
                Base = { FollowsUserBackgroundOpacity = true },
                Message = Markdown.Parse(Texts.Fill("SprocketConnector.Setup.EditsLost", "group", GroupName)),
                ShowsCancel = false,
                DefaultButton = MessageBoxAnswer.No,
                YesText = Texts.Get("SprocketConnector.Picker.Confirm"),
                NoText = Texts.Get("SprocketConnector.Picker.GoBack"),
                YesCommand = new RelayCommand(() =>
                {
                    question.Close();
                    Join(group);
                }),
                NoCommand = new RelayCommand(() =>
                {
                    question.Close();
                    StayInGroup();
                })
            };
            _workspace.Open(question);
        }

        // Shows the group the connector is in again, and names it to the server, which lets go of the group it looked up for
        // this screen and so keeps from other players; its answer is not waited for.
        void StayInGroup()
        {
            ShowGroup(GroupName, _members);
            _look(GroupName);
        }

        // Shows target's lists in place of the draft's, as the connector is to join it.
        void Join(GroupView target)
        {
            GroupName = target.Name;
            _draft.Load(target.Lists);
            _offers.Show();
            _requests.Show();
            _isEdited = true;
            _areListsEdited = false;
            ShowGroup(target.Name, MembersWith(target));
        }

        // How many connectors share group with this one in it: its own group already counts it, another is one more.
        int MembersWith(GroupView group) => GroupNames.AreSame(group.Name, _view?.Group) ? group.Members : group.Members + 1;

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
