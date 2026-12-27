using System;
using System.ComponentModel;
using System.Linq;
using FluentAllocation.Controls;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;

namespace FluentAllocation.Views
{
    // a project in its tab, on the session of that tab
    public sealed partial class ProjectPage : Page
    {
        // === fields ===

        // the run below the separator, which stays in place while the settings scroll; a first cut
        private const double RunAreaHeight = 72; // 16 + a 40 high button + 16, the page padding

        private const double SearchGap = 8; // between a command bar and its search box

        private readonly CommandBarOverflow _participantOverflow;
        private readonly CommandBarOverflow _optionOverflow;

        public ProjectViewModel ViewModel { get; }


        // === constructor ===

        public ProjectPage(ProjectSession session)
        {
            ViewModel = new ProjectViewModel(session, App.FileDialogs);
            this.InitializeComponent();
            RunArea.Height = RunAreaHeight;

            // the room of a bar is its column, the tools row without the search box and the gap before it
            _participantOverflow = new CommandBarOverflow(ParticipantCommands, () => ParticipantToolsGrid.ActualWidth - ParticipantSearch.ActualWidth - SearchGap);
            _optionOverflow = new CommandBarOverflow(OptionCommands, () => OptionToolsGrid.ActualWidth - OptionSearch.ActualWidth - SearchGap);

            ParticipantTables.CountText = count => count == 1 ? "1 participant" : $"{count} participants";
            ParticipantTables.Model = ViewModel.ParticipantTable.Table;
            OptionTables.CountText = count => count == 1 ? "1 option" : $"{count} options";
            OptionTables.Model = ViewModel.OptionTable.Table;

            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            ViewModel.ParticipantTable.Table.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TableModel.GroupColumn)) UpdateGroupLabel();
            };
            ShowStep(ViewModel.SelectedTabIndex);
        }


        // === function bindings ===

        public InfoBarSeverity ExportSeverity(bool failed) => failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;

        public InfoBarSeverity ProblemSeverity(bool hasErrors) => hasErrors ? InfoBarSeverity.Error : InfoBarSeverity.Warning;


        // === undo ===

        private void Undo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Run(ViewModel.UndoCommand, args);

        private void Redo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Run(ViewModel.RedoCommand, args);

        // not while a text box has the focus, which undoes its own typing
        private void Run(System.Windows.Input.ICommand command, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return;
            args.Handled = true;
            if (command.CanExecute(null)) command.Execute(null);
        }


        // === steps ===

        private void Steps_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
        {
            int index = sender.Items.IndexOf(sender.SelectedItem);
            if (index >= 0) ViewModel.SelectedTabIndex = index;
        }

        // the view model changed its step (a run that succeeds moves on to the result, a load back to the
        // participants): the selector bar and the panels follow
        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ProjectViewModel.SelectedTabIndex)) ShowStep(ViewModel.SelectedTabIndex);
        }

        private void ShowStep(int index)
        {
            index = Math.Clamp(index, 0, Steps.Items.Count - 1);
            if (Steps.SelectedItem != Steps.Items[index]) Steps.SelectedItem = Steps.Items[index];
            ParticipantsPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            OptionsPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            LotteryPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
            ResultPanel.Visibility = index == 3 ? Visibility.Visible : Visibility.Collapsed;
        }


        // === table tools ===

        // the room of a command bar changed: its commands move between the bar and its "more" menu
        private void ParticipantTools_SizeChanged(object sender, SizeChangedEventArgs e) => _participantOverflow.Update();

        private void OptionTools_SizeChanged(object sender, SizeChangedEventArgs e) => _optionOverflow.Update();


        // === participants ===

        // a new participant at the end, with its name open to type
        private void AddParticipant_Click(object sender, RoutedEventArgs e)
        {
            TableRow row = ViewModel.ParticipantTable.Table.AddRow();
            ParticipantTables.EditCell(row, 1);
        }

        private void DeleteParticipants_Click(object sender, RoutedEventArgs e) => ViewModel.ParticipantTable.Table.RemoveChecked();

        private void PasteParticipants_Click(object sender, RoutedEventArgs e) => PasteRows(ViewModel.ParticipantTable.Table);

        private void ParticipantColumns_Click(object sender, RoutedEventArgs e) => ShowColumns(ViewModel.ParticipantTable.Table, ParticipantColumnsButton);

        private void PreviousParticipantProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.ParticipantTable.Table, ParticipantTables, backwards: true);

        private void NextParticipantProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.ParticipantTable.Table, ParticipantTables, backwards: false);

        // opens the group menu: none, or one of the attributes
        private void GroupButton_Click(object sender, RoutedEventArgs e)
        {
            TableModel table = ViewModel.ParticipantTable.Table;
            var menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            menu.Items.Add(GroupItem("None", null, table));
            foreach (TableColumn column in ViewModel.ParticipantTable.GroupColumns) menu.Items.Add(GroupItem(column.Header, column, table));
            menu.ShowAt(GroupButton, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
        }

        private static RadioMenuFlyoutItem GroupItem(string text, TableColumn? column, TableModel table)
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = "GroupBy", IsChecked = table.GroupColumn == column };
            item.Click += (_, _) => table.GroupColumn = column;
            return item;
        }

        private void UpdateGroupLabel()
        {
            GroupButton.Label = $"Group by: {ViewModel.ParticipantTable.Table.GroupColumn?.Header ?? "None"}";
        }


        // === options ===

        private void AddOption_Click(object sender, RoutedEventArgs e)
        {
            TableRow row = ViewModel.OptionTable.Table.AddRow();
            OptionTables.EditCell(row, 1);
        }

        private void DeleteOptions_Click(object sender, RoutedEventArgs e) => ViewModel.OptionTable.Table.RemoveChecked();

        private void PasteOptions_Click(object sender, RoutedEventArgs e) => PasteRows(ViewModel.OptionTable.Table);

        private void OptionColumns_Click(object sender, RoutedEventArgs e) => ShowColumns(ViewModel.OptionTable.Table, OptionColumnsButton);

        private void PreviousOptionProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.OptionTable.Table, OptionTables, backwards: true);

        private void NextOptionProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.OptionTable.Table, OptionTables, backwards: false);


        // === both tables ===

        private static async void PasteRows(TableModel table)
        {
            DataPackageView content = Clipboard.GetContent();
            if (content.Contains(StandardDataFormats.Text)) table.AppendRows(await content.GetTextAsync());
        }

        // opens the column menu: a check box per column; the last one shown cannot be hidden
        private static void ShowColumns(TableModel table, FrameworkElement button)
        {
            var menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            foreach (TableColumn column in table.Columns)
            {
                var item = new ToggleMenuFlyoutItem { Text = column.Header, IsChecked = column.IsVisible };
                item.IsEnabled = !column.IsVisible || table.VisibleColumns.Count > 1;
                item.Click += (_, _) => column.IsVisible = item.IsChecked;
                menu.Items.Add(item);
            }
            menu.ShowAt(button, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
        }

        // moves to the next or previous problem: from the current cell, or from the start without one
        private static void GoToProblem(TableModel table, DataTableGroups tables, bool backwards)
        {
            int row = tables.CurrentRow, column = tables.CurrentColumn;
            if (row < 0) (row, column) = backwards ? (0, 0) : (0, -1);
            (int Row, int Column)? problem = table.NextProblem(row, column, backwards);
            if (problem is { } place) tables.Select(place.Row, place.Column);
        }
    }
}
