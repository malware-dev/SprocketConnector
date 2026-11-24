using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Lumel.Controls;
using Lumel.Images;
using Lumel;
using Lumel.Input;
using Lumel.Screens;
using Lumel.Text;
using Lumel.Windows;
using SprocketConnector.Setup;

namespace SprocketConnector.SetupScreen
{
    /// <summary>
    ///     The window that picks what to add to a list: single items and gases, or whole kinds by their headings, found by
    ///     typing part of their names, and added together.
    /// </summary>
    public partial class ItemPicker
    {
        readonly Workspace _workspace;
        readonly ItemCatalog _catalog;
        readonly TransferList _list;
        readonly Action<IReadOnlyList<TransferEntry>> _picked;
        readonly List<Choice> _choices = new List<Choice>();
        readonly List<Heading> _headings = new List<Heading>();
        readonly List<CatalogEntry> _ticked = new List<CatalogEntry>();
        readonly RelayCommand _addCommand;
        Choice _anchor;    // the row last pressed, where a Shift press starts its run
        MessageBox _question;    // the replace question last asked, which closes with the picker

        /// <summary>
        ///     Initializes the picker, opened in <paramref name="workspace" />, over <paramref name="catalog" />, leaving out
        ///     what <paramref name="list" /> holds and showing the kinds it holds whole as covered; <paramref name="picked" />
        ///     runs with a new entry for each kind and each item picked, the kinds first.
        /// </summary>
        public ItemPicker(Workspace workspace, ItemCatalog catalog, TransferList list, Action<IReadOnlyList<TransferEntry>> picked)
        {
            _workspace = workspace;
            _catalog = catalog;
            _list = list;
            _picked = picked;
            CreateView();
            AddChoices(catalog, list);
            _search.Edited += Filter;
            _add.Command = _addCommand = new RelayCommand(AddTicked);
            _cancel.Command = new RelayCommand(Close);
            // The question belongs to this picker, and goes with it.
            Closed += reason =>
            {
                if (_question != null && _question.IsOpen)
                    _question.Close();
            };
            ShowTicked();
        }

        // The rows are made once; a search only shows and hides them.
        void AddChoices(ItemCatalog catalog, TransferList list)
        {
            Heading heading = null;
            foreach (var entry in catalog.Entries)
            {
                // The heading first, so a kind whose every item the list holds on its own can still be added whole.
                if (heading == null || heading.Kind != entry.Kind)
                {
                    var kind = new Heading { Kind = entry.Kind, IsHeld = list.Find(entry.Kind) != null };
                    kind.Row = PickerRow.ForKind(Symbols.MarkOf(entry.Kind), KindNames.Heading(entry.Kind), new RelayCommand(() => PickKind(kind, HeldModifier.Also, 1)));
                    kind.Row.Tip = new Tip(Texts.Get("SprocketConnector.Picker.KindTip"));
                    kind.Row.Picked += (held, presses) => PickKind(kind, held, presses);
                    heading = kind;
                    _headings.Add(heading);
                    _results.Children.Add(heading.Row);
                    ShowHeading(heading);
                }

                if (list.Find(entry.What) != null)
                    continue;
                var choice = new Choice { Entry = entry, Heading = heading };
                choice.Row = PickerRow.ForItem(Symbols.IconOf(entry.What), Symbols.MarkOf(entry.What), entry.Name, new RelayCommand(() => Pick(choice, HeldModifier.Also, 1)));
                choice.Row.Picked += (held, presses) => Pick(choice, held, presses);
                heading.Choices.Add(choice);
                _choices.Add(choice);
                _results.Children.Add(choice.Row);
                ShowChoice(choice);
            }
        }

        // What is ticked stays ticked while a search hides it.
        void Filter()
        {
            var search = _search.Text ?? "";
            var compare = CultureInfo.CurrentCulture.CompareInfo;
            foreach (var choice in _choices)
                choice.Row.IsVisible = search.Length == 0 || compare.IndexOf(choice.Entry.Name, search, CompareOptions.IgnoreCase) >= 0;
            // A heading shows while any of its rows does, while the search matches its own name, and, with no rows left as its
            // every item is listed already, while there is no search.
            foreach (var heading in _headings)
            {
                // A search for the kind's own name finds its heading, so a whole kind can be found by name.
                var anyShown = search.Length > 0 && compare.IndexOf(KindNames.Heading(heading.Kind), search, CompareOptions.IgnoreCase) >= 0
                    || heading.Choices.Count == 0 && search.Length == 0;
                foreach (var choice in heading.Choices)
                    anyShown |= choice.Row.IsVisible;
                heading.Row.IsVisible = anyShown;
            }
        }

        // As Sprocket's block picker takes a block: alone, this one only, and a second press in quick succession adds it at
        // once; with Ctrl, or by its box, this one as well; with Shift, every row shown from the last one pressed to this.
        void Pick(Choice choice, HeldModifier held, int presses)
        {
            if (IsCoveredByKind(choice))
                return;
            if (held == HeldModifier.Through && _anchor != null)
            {
                Span(_anchor, choice);
                ShowTicked();
                return;
            }

            _anchor = choice;
            if (held == HeldModifier.Also)
                Tick(choice, !choice.IsTicked);
            else
            {
                Clear();
                Tick(choice, true);
            }

            ShowTicked();
            if (held == HeldModifier.Alone && presses > 1)
                AddTicked();
        }

        // A kind's heading has no run of its own: Shift is taken as Ctrl.
        void PickKind(Heading heading, HeldModifier held, int presses)
        {
            if (heading.IsHeld)
                return;
            if (held == HeldModifier.Alone)
            {
                Clear();
                TickKind(heading, true);
            }
            else
                TickKind(heading, !heading.IsTicked);

            ShowTicked();
            if (held == HeldModifier.Alone && presses > 1)
                AddTicked();
        }

        // Takes every row shown from one to the other, in the order listed, and nothing else; rows a kind covers are passed over.
        void Span(Choice from, Choice to)
        {
            var first = _choices.IndexOf(from);
            var last = _choices.IndexOf(to);
            if (first > last)
            {
                var swap = first;
                first = last;
                last = swap;
            }

            Clear();
            for (var i = first; i <= last; i++)
            {
                if (_choices[i].Row.IsVisible && !IsCoveredByKind(_choices[i]))
                    Tick(_choices[i], true);
            }
        }

        void Clear()
        {
            foreach (var heading in _headings)
            {
                if (heading.IsTicked)
                    TickKind(heading, false);
            }

            foreach (var choice in _choices)
                Tick(choice, false);
        }

        void Tick(Choice choice, bool ticked)
        {
            if (choice.IsTicked == ticked)
                return;
            choice.IsTicked = ticked;
            if (ticked)
                _ticked.Add(choice.Entry);
            else
                _ticked.Remove(choice.Entry);
            ShowChoice(choice);
        }

        // A ticked kind picks the kind itself, whatever the search shows, so items a mod adds later belong to it too. Its
        // rows show as covered, and rows ticked on their own before are let go, the kind holding them, until it is unticked.
        void TickKind(Heading heading, bool ticked)
        {
            if (heading.IsTicked == ticked)
                return;
            heading.IsTicked = ticked;
            ShowHeading(heading);
            foreach (var choice in heading.Choices)
            {
                if (ticked && choice.IsTicked)
                {
                    Tick(choice, false);
                    heading.Released.Add(choice);
                }
                else if (!ticked && heading.Released.Contains(choice))
                    Tick(choice, true);

                ShowChoice(choice);
            }

            if (!ticked)
                heading.Released.Clear();
        }

        static bool IsCoveredByKind(Choice choice) => choice.Heading.IsTicked || choice.Heading.IsHeld;

        static void ShowHeading(Heading heading)
        {
            heading.Row.IsTicked = heading.IsTicked || heading.IsHeld;
            heading.Row.IsPickable = !heading.IsHeld;
        }

        // A row under a kind ticked or held whole is covered by it: shown ticked, and not to be pressed on its own.
        static void ShowChoice(Choice choice)
        {
            var covered = IsCoveredByKind(choice);
            choice.Row.IsTicked = covered || choice.IsTicked;
            choice.Row.IsPickable = !covered;
        }
        void ShowTicked()
        {
            var count = _ticked.Count;
            foreach (var heading in _headings)
            {
                if (heading.IsTicked)
                    count++;
            }

            _add.Text = count == 0 ? Texts.Get("SprocketConnector.Picker.Add") : Texts.Fill("SprocketConnector.Picker.AddCount", "count", count.ToString(CultureInfo.CurrentCulture));
            // A list holds no more than the server keeps: more is refused here, where the player can see why, not lost later.
            var fits = _list.Entries.Count - ListedReplaced() + count <= ConnectorSetup.MostEntries;
            _addCommand.CanExecute = count > 0 && fits;
            _add.Tip = fits ? null : new Tip(Texts.Fill("SprocketConnector.Picker.TooMany", "count", ConnectorSetup.MostEntries.ToString(CultureInfo.CurrentCulture)));
        }

        // A kind takes the place of single items of it: where that drops any the player picked, here or in the list
        // before, the player is asked first, in case the heading was ticked by accident.
        void AddTicked()
        {
            // A second press in quick succession adds without the button: the same limit holds for it.
            if (!_addCommand.CanExecute)
                return;
            var dropped = Dropped();
            if (dropped.Length == 0)
            {
                Commit();
                return;
            }

            MessageBox question = null;
            _question = question = new MessageBox
            {
                Base = { FollowsUserBackgroundOpacity = true },
                Message = Markdown.Parse(dropped),
                ShowsCancel = false,
                DefaultButton = MessageBoxAnswer.No,
                YesText = Texts.Get("SprocketConnector.Picker.Confirm"),
                NoText = Texts.Get("SprocketConnector.Picker.GoBack"),
                YesCommand = new RelayCommand(() =>
                {
                    question.Close();
                    Commit();
                }),
                NoCommand = new RelayCommand(() => question.Close())
            };
            _workspace.Open(question);
        }

        // The question asked before a kind picked whole replaces single items picked on their own, here or in the list
        // before; empty where none would be replaced. It counts the items rather than naming them: a kind can hold a great many.
        string Dropped()
        {
            var count = Replaced();
            if (count == 0)
                return "";
            return count == 1
                ? Texts.Get("SprocketConnector.Picker.ReplacesOne")
                : Texts.Fill("SprocketConnector.Picker.ReplacesMany", "count", count.ToString(CultureInfo.CurrentCulture));
        }

        // How many single items the ticked kinds take the place of: ticked on their own here before, or in the list already.
        int Replaced()
        {
            var count = ListedReplaced();
            foreach (var heading in _headings)
            {
                if (heading.IsTicked)
                    count += heading.Released.Count;
            }

            return count;
        }

        // How many entries already in the list the ticked kinds take the place of, which adding them frees.
        int ListedReplaced()
        {
            var count = 0;
            foreach (var heading in _headings)
            {
                if (!heading.IsTicked)
                    continue;
                foreach (var entry in _list.Entries)
                {
                    if (!entry.IsKind && ItemKinds.Of(entry.What) == heading.Kind)
                        count++;
                }
            }

            return count;
        }

        void Commit()
        {
            // A picker closed meanwhile, with its setup window, has no draft left to add to.
            if (!IsOpen)
                return;
            var picked = new List<TransferEntry>();
            foreach (var heading in _headings)
            {
                if (heading.IsTicked)
                    picked.Add(new TransferEntry { Kind = heading.Kind, Limit = EntryLimit.None });
            }

            foreach (var entry in _ticked)
                picked.Add(new TransferEntry { What = entry.What, Limit = EntryLimit.None });
            Close();
            _picked(picked);
        }

        /// <summary>A kind's heading among the results, with its row, its tick and the rows under it.</summary>
        sealed class Heading
        {
            public ItemKind Kind;
            public PickerRow Row;
            public bool IsTicked;
            public bool IsHeld;    // the list holds the kind whole already
            public readonly List<Choice> Released = new List<Choice>();    // ticked on their own before the kind was
            public readonly List<Choice> Choices = new List<Choice>();
        }

        /// <summary>One item or gas among the results, with its row, its tick and the heading it sits under.</summary>
        sealed class Choice
        {
            public CatalogEntry Entry;
            public PickerRow Row;
            public Heading Heading;
            public bool IsTicked;
        }
    }
}
