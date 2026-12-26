using System.Globalization;
using FluentAllocation.Controls;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Markup;
using WinUI.TableView;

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

            ViewModel.ParticipantTable.ColumnsChanged += BuildParticipantColumns;
            BuildParticipantColumns();
        }

        public InfoBarSeverity ExportSeverity(bool failed) => failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;

        public InfoBarSeverity ProblemSeverity(bool hasErrors) => hasErrors ? InfoBarSeverity.Error : InfoBarSeverity.Warning;


        // === participant table ===

        // one template column per cell, since the attributes and priorities differ from project to project; a cell
        // draws a red or an amber frame around its text, bound to the cell, so a check shows the moment it runs
        // (a conditional cell style of the table is only applied when a row is built, not when its item changes);
        // a template column sorts and filters nothing by itself, so each one names the text it shows
        private void BuildParticipantColumns()
        {
            ParticipantTable.Columns.Clear();

            ParticipantTableViewModel table = ViewModel.ParticipantTable;
            for (int index = 0; index < table.ColumnHeaders.Count; index++)
            {
                string textPath = string.Format(CultureInfo.InvariantCulture, "Cells[{0}].Text", index);
                ParticipantTable.Columns.Add(new TableCellColumn
                {
                    CellIndex = index,
                    Header = table.ColumnHeaders[index],
                    CellTemplate = CellTemplateOf(CellXaml(index)),
                    EditingTemplate = CellTemplateOf(table.IsPriorityColumn(index) ? PriorityEditorXaml() : TextEditorXaml()),
                    CanSort = true,
                    CanFilter = true,
                    SortMemberPath = textPath,
                    OperationContentBinding = new Binding { Path = new PropertyPath(textPath) }, // filter values and copy
                    Width = new GridLength(index == 1 ? 2 : 1, GridUnitType.Star)
                });
            }
        }

        // the text sits as far in as the column headers; the frame lines the cell a little inside its edges, so
        // it never touches the grid lines or the next cell; first cut
        private const string TextInset = "12,0,12,0";
        private const string FrameInset = "4,4,4,4";

        private static DataTemplate CellTemplateOf(string body)
        {
            return (DataTemplate)XamlReader.Load(
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" + body + "</DataTemplate>");
        }

        private static string CellXaml(int index)
        {
            string cell = string.Format(CultureInfo.InvariantCulture, "Cells[{0}]", index);
            return $"""
                <Grid Background="Transparent" ToolTipService.ToolTip="{"{"}Binding {cell}.Problem{"}"}">
                    <Border Margin="{FrameInset}" BorderThickness="2" CornerRadius="4" BorderBrush="{"{"}ThemeResource SystemFillColorCriticalBrush{"}"}" Opacity="{"{"}Binding {cell}.ErrorOpacity{"}"}" />
                    <Border Margin="{FrameInset}" BorderThickness="2" CornerRadius="4" BorderBrush="{"{"}ThemeResource SystemFillColorCautionBrush{"}"}" Opacity="{"{"}Binding {cell}.WarningOpacity{"}"}" />
                    <TextBlock Margin="{TextInset}" VerticalAlignment="Center" Text="{"{"}Binding {cell}.Text{"}"}" TextTrimming="CharacterEllipsis" />
                </Grid>
                """;
        }

        // the editors get their text from the column (TableCellColumn), not from a binding
        private static string TextEditorXaml()
        {
            return "<TextBox VerticalAlignment=\"Center\" />";
        }

        // an editable combo box, which completes the option names while typing
        private static string PriorityEditorXaml()
        {
            return "<ComboBox HorizontalAlignment=\"Stretch\" VerticalAlignment=\"Center\" IsEditable=\"True\" ItemsSource=\"{Binding OptionNames}\" />";
        }
    }
}
