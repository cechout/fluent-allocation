using System.Globalization;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
        // draws a red or an amber frame over its text, bound to the cell, so a check shows the moment it runs
        // (a conditional cell style of the table is only applied when a row is built, not when its item changes)
        private void BuildParticipantColumns()
        {
            ParticipantTable.Columns.Clear();

            ParticipantTableViewModel table = ViewModel.ParticipantTable;
            for (int index = 0; index < table.ColumnHeaders.Count; index++)
            {
                ParticipantTable.Columns.Add(new TableViewTemplateColumn
                {
                    Header = table.ColumnHeaders[index],
                    CellTemplate = CellTemplateOf(CellXaml(index)),
                    EditingTemplate = CellTemplateOf(table.IsPriorityColumn(index) ? PriorityEditorXaml(index) : TextEditorXaml(index)),
                    SortMemberPath = $"Cells[{index}].Text",
                    Width = new GridLength(index == 1 ? 2 : 1, GridUnitType.Star)
                });
            }
        }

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
                    <Border Margin="-6,2" BorderThickness="2" CornerRadius="4" BorderBrush="{"{"}ThemeResource SystemFillColorCriticalBrush{"}"}" Opacity="{"{"}Binding {cell}.ErrorOpacity{"}"}" />
                    <Border Margin="-6,2" BorderThickness="2" CornerRadius="4" BorderBrush="{"{"}ThemeResource SystemFillColorCautionBrush{"}"}" Opacity="{"{"}Binding {cell}.WarningOpacity{"}"}" />
                    <TextBlock VerticalAlignment="Center" Text="{"{"}Binding {cell}.Text{"}"}" TextTrimming="CharacterEllipsis" />
                </Grid>
                """;
        }

        private static string TextEditorXaml(int index)
        {
            return $"<TextBox Text=\"{{Binding Cells[{index}].Text, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged}}\" />";
        }

        // an editable combo box, which completes the option names while typing
        private static string PriorityEditorXaml(int index)
        {
            return $"<ComboBox HorizontalAlignment=\"Stretch\" IsEditable=\"True\" ItemsSource=\"{{Binding OptionNames}}\" Text=\"{{Binding Cells[{index}].Text, Mode=TwoWay}}\" />";
        }
    }
}
