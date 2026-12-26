using System;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.ApplicationModel.DataTransfer;

namespace FluentAllocation.Views
{
    // the open project; cached, and its view model starts over whenever another project opens
    public sealed partial class ProjectPage : Page
    {
        // the run below the separator, which stays in place while the settings scroll; a first cut
        private const double RunAreaHeight = 56; // 8 + a 40 high button + 8

        public ProjectViewModel ViewModel { get; } = new ProjectViewModel(App.Session, App.FileDialogs);

        public ProjectPage()
        {
            this.InitializeComponent();
            RunArea.Height = RunAreaHeight;

            ParticipantTable.Model = ViewModel.ParticipantTable.Table;
        }

        public InfoBarSeverity ExportSeverity(bool failed) => failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;

        public InfoBarSeverity ProblemSeverity(bool hasErrors) => hasErrors ? InfoBarSeverity.Error : InfoBarSeverity.Warning;


        // === participant table ===

        private async void PasteRows_Click(object sender, RoutedEventArgs e)
        {
            DataPackageView content = Clipboard.GetContent();
            if (content.Contains(StandardDataFormats.Text)) ViewModel.ParticipantTable.Table.AppendRows(await content.GetTextAsync());
        }

        // a new participant at the end, with its name open to type
        private void AddParticipant_Click(object sender, RoutedEventArgs e)
        {
            TableRow row = ViewModel.ParticipantTable.Table.AddRow();
            ParticipantTable.EditCell(row, 1);
        }

        private void DeleteParticipants_Click(object sender, RoutedEventArgs e) => ViewModel.ParticipantTable.Table.RemoveChecked();

        // a box per column; the last one shown cannot be hidden
        private void ColumnsButton_Click(object sender, RoutedEventArgs e)
        {
            TableModel table = ViewModel.ParticipantTable.Table;
            var menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            foreach (TableColumn column in table.Columns)
            {
                var item = new ToggleMenuFlyoutItem { Text = column.Header, IsChecked = column.IsVisible };
                item.IsEnabled = !column.IsVisible || table.VisibleColumns.Count > 1;
                item.Click += (_, _) => column.IsVisible = item.IsChecked;
                menu.Items.Add(item);
            }
            menu.ShowAt(ColumnsButton, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
        }

        private void PreviousProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(backwards: true);

        private void NextProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(backwards: false);

        // from the current cell, or from the start without one
        private void GoToProblem(bool backwards)
        {
            int row = ParticipantTable.CurrentRow, column = ParticipantTable.CurrentColumn;
            if (row < 0) (row, column) = backwards ? (0, 0) : (0, -1);
            (int Row, int Column)? problem = ViewModel.ParticipantTable.Table.NextProblem(row, column, backwards);
            if (problem is { } place) ParticipantTable.Select(place.Row, place.Column);
        }
    }
}
