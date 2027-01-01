using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.WinUI.Controls;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Controls
{
    // the table:
    // the rows of a model in settings expanders
    // - not grouped: one expander with every row
    // - grouped: one expander per value of the group column
    //
    // each expander holds a DataTable of its rows
    public sealed partial class DataTableGroups : StackPanel
    {
        // === fields ===

        private const double ExpanderGap = 16; // between the expanders, and above the first

        private TableModel? _model;
        // the expanders with their tables, top to bottom; Group is null while the model is not grouped
        private readonly List<(SettingsExpander Expander, DataTable Table, TableGroup? Group)> _parts = [];
        private DataTable? _current; // the table that had the focus last
        private bool _refreshQueued; // an edit moves its row once the input that made it is handled


        // === what the expanders say ===

        public string Glyph { get; set; } = "\uE716"; // the icon of every expander
        public string Title { get; set; } = string.Empty; // the title of the one expander while nothing is grouped, e.g. "All participants"
        public string Description { get; set; } = string.Empty; // its static description, e.g. "One row for each participant and their wishes"
        public Func<int, string> CountText { get; set; } = count => count.ToString(); // the count at the right of an expander, from its rows

        // the column header over every group, under the top bar;
        // the column titles in the groups are labels then, and a new column is named there
        public DataTable? Header { get; set; }

        // the tables are only shown, as an example:
        // - no check column, no sorting, no row to tick
        // - no gap above the first expander, the page places it
        public bool IsStatic { get; set; }


        // === model ===

        public TableModel? Model
        {
            get => _model;
            set
            {
                if (_model != null)
                {
                    _model.GroupsChanged -= Rebuild;
                    _model.Edited -= Model_Edited;
                    _model.VisibleRows.CollectionChanged -= VisibleRows_CollectionChanged;
                }
                _model = value;
                if (_model != null)
                {
                    _model.GroupsChanged += Rebuild;
                    _model.Edited += Model_Edited;
                    _model.VisibleRows.CollectionChanged += VisibleRows_CollectionChanged;
                }
                Rebuild();
            }
        }

        public int CurrentRow => _current?.CurrentRow ?? -1; // the current cell as a place in the visible rows of the model; -1 while there is none
        public int CurrentColumn => _current?.CurrentColumn ?? -1;

        // puts the current cell on a place in the visible rows of the model, in the table that holds it, and opens
        // its expander
        public void Select(int row, int column)
        {
            (SettingsExpander Expander, DataTable Table, TableGroup? Group) part = _parts.FirstOrDefault(part => part.Table.Holds(row));
            if (part.Table == null) return;
            part.Expander.IsExpanded = true;
            _current = part.Table;
            part.Table.Select(row, column);
        }

        // opens the rename box of a column, in the column header over every group, or in the first table without one;
        //
        // queued, since the tables may just have been built again
        public void BeginRename(TableColumn column)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (Header != null)
                {
                    Header.BeginRename(column);
                    return;
                }
                if (_parts.Count == 0) return;
                _parts[0].Expander.IsExpanded = true;
                _parts[0].Table.BeginRename(column);
            });
        }

        // starts typing into a cell of a row just added;
        //
        // queued, since the expanders of a grouped table are built again by the add, so the edit waits for their layout
        public void EditCell(TableRow row, int column)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                int index = _model?.VisibleRows.IndexOf(row) ?? -1;
                (SettingsExpander Expander, DataTable Table, TableGroup? Group) part = _parts.FirstOrDefault(part => part.Table.Holds(index));
                if (part.Table == null) return;
                part.Expander.IsExpanded = true;
                _current = part.Table;
                part.Table.EditCell(row, column);
            });
        }


        // === edits ===

        // the model was edited:
        // a sorted or grouped table puts the edited row where it belongs;
        //
        // queued until the key or click that made the edit is handled, so Enter still moves on to the row below first,
        // and the current cell stays on its row
        private void Model_Edited()
        {
            if (_model == null || !_model.MovesRowsOnEdit || _refreshQueued) return;
            _refreshQueued = true;
            DispatcherQueue.TryEnqueue(RefreshAfterEdit);
        }

        // refreshes the model and puts the current cell back on the row it was on, wherever that row went
        private void RefreshAfterEdit()
        {
            _refreshQueued = false;
            if (_model == null || _parts.Any(part => part.Table.IsEditing)) return; // its commit is the next edit
            int place = CurrentRow, column = CurrentColumn;
            TableRow? row = place >= 0 && place < _model.VisibleRows.Count ? _model.VisibleRows[place] : null;
            _model.Refresh();
            if (row != null) SelectRow(row, column);
        }

        // puts the current cell on a row of the model;
        // grouped, the tables are built again by the refresh and take the focus only once they are loaded
        private void SelectRow(TableRow row, int column)
        {
            int index = _model?.VisibleRows.IndexOf(row) ?? -1;
            DataTable? table = _parts.FirstOrDefault(part => part.Table.Holds(index)).Table;
            if (table == null) return;
            if (table.IsLoaded)
            {
                Select(index, column);
                return;
            }
            void Loaded(object sender, RoutedEventArgs e)
            {
                table.Loaded -= Loaded;
                Select(index, column);
            }
            table.Loaded += Loaded;
        }


        // === building ===

        // builds the expanders: one with every row, or one per group
        private void Rebuild()
        {
            // the same groups again (a sort, an edit that moves a row between them) keep their expanders and tables,
            // so nothing flickers and a column title keeps the pointer for a double click
            if (_model?.GroupColumn is TableColumn column && _parts.Count > 0 && _parts.Count == _model.Groups.Count
                && _parts.Select(part => part.Group?.Key).SequenceEqual(_model.Groups.Select(group => group.Key)))
            {
                for (int index = 0; index < _parts.Count; index++)
                {
                    (SettingsExpander expander, DataTable table, TableGroup? _) = _parts[index];
                    TableGroup group = _model.Groups[index];
                    table.Group = group;
                    if (group.Key.Length == 0) expander.Header = Line($"No {column.Header}");
                    expander.Description = Line(column.Header);
                    if (expander.Content is TextBlock count) count.Text = CountText(group.Rows.Count);
                    _parts[index] = (expander, table, group);
                }
                return;
            }

            foreach ((SettingsExpander expander, DataTable table, TableGroup? _) in _parts) table.Model = null;
            _parts.Clear();
            Children.Clear();
            _current = null;
            if (_model == null) return;

            if (_model.GroupColumn == null)
            {
                Add(Title, Description, null);
            }
            else
            {
                foreach (TableGroup group in _model.Groups)
                {
                    Add(group.Key.Length > 0 ? group.Key : $"No {_model.GroupColumn.Header}", _model.GroupColumn.Header, group);
                }
            }
        }

        // adds one expander, with a table of the rows of a group or, without a group, of every row
        private void Add(string title, string description, TableGroup? group)
        {
            var table = new DataTable { LabelsOnly = Header != null, IsStatic = IsStatic };
            table.Model = _model;
            table.Group = group;
            table.GotFocus += (_, _) => _current = table;

            // the table is the one card of the expander, flush with it on every side
            var card = new SettingsCard
            {
                MinHeight = 0,
                Margin = new Thickness(0),
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = new SolidColorBrush(Colors.Transparent),
                BorderThickness = new Thickness(0),
                ContentAlignment = ContentAlignment.Vertical,
                CornerRadius = new CornerRadius(0),
                Content = table
            };

            var expander = new SettingsExpander
            {
                Margin = new Thickness(0, IsStatic ? 0 : ExpanderGap, 0, 0),
                IsExpanded = !_model!.IsCollapsed(title), // the model keeps the groups closed, so they are saved with its view
                HeaderIcon = new FontIcon { Glyph = Glyph },
                Header = Line(title),
                Description = description.Length > 0 ? Line(description) : null!, // none, so the title sits in the middle
                Content = CountBlock(CountText(group?.Rows.Count ?? _model!.VisibleRows.Count))
            };
            AutomationProperties.SetName(expander, title);
            expander.Resources["SettingsCardHeaderIconMargin"] = new Thickness(2, 0, 16, 0);

            // --- workaround: SettingsCard left-aligns its content below the wrap threshold ---
            // problem: below SettingsCardWrapThreshold (476) RightWrapped beats the Vertical state and aligns the
            // content left, so the table takes the width of its first cell (ContentAlignmentStates);
            // no public issue found, the states are in the template:
            // https://github.com/CommunityToolkit/Windows/blob/v8.2.251219/components/SettingsControls/src/SettingsCard/SettingsCard.xaml
            // fix: a threshold of 0, so RightWrapped never triggers
            expander.Resources["SettingsCardWrapThreshold"] = 0.0;

            expander.Items.Add(card);
            SettingsExpanderRepaintFix.Attach(expander);
            expander.Expanded += (_, _) => _model?.SetCollapsed(title, false);
            expander.Collapsed += (_, _) => _model?.SetCollapsed(title, true);

            _parts.Add((expander, table, group));
            Children.Add(expander);
        }

        // the count, secondary caption text; from markup, so its brush follows a theme switch
        private static TextBlock CountBlock(string text)
        {
            var block = (TextBlock)XamlReader.Load(
                "<TextBlock xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" "
                + "Foreground=\"{ThemeResource TextFillColorSecondaryBrush}\" Style=\"{StaticResource CaptionTextBlockStyle}\" "
                + "Typography.NumeralAlignment=\"Tabular\" />");
            block.Text = text;
            return block;
        }

        // a title or a description of an expander, which trims where it would wrap
        private static TextBlock Line(string text) => new() { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };

        // the count of the one expander follows adds and removes; a grouped table is built again on those
        private void VisibleRows_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (_model == null || _model.GroupColumn != null || _parts.Count != 1) return;
            if (_parts[0].Expander.Content is TextBlock count) count.Text = CountText(_model.VisibleRows.Count);
        }
    }
}
