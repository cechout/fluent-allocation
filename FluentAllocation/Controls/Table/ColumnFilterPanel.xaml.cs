using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // one value of the column filter, with the label its check box shows:
    // "Sales" in 3 rows → "Sales  3"
    // no text in 2 rows → "(Empty)  2"
    public sealed partial class FilterChoice : ObservableObject
    {
        public FilterChoice(TableFilterValue value)
        {
            Value = value.Value;
            Name = value.Value.Length == 0 ? "(Empty)" : value.Value;
            Label = $"{Name}  {value.Count}";
            IsSelected = value.IsSelected;
        }

        public string Value { get; }

        public string Name { get; } // the value as the list names it, "(Empty)" for none; what the search goes by

        public string Label { get; }

        [ObservableProperty]
        public partial bool IsSelected { get; set; }
    }

    // the column filter:
    // the values of one column, a check box each, with a search over them
    // - OK: hands the ticked values to Apply
    // - Cancel and a light dismiss: leave the filter alone
    public sealed partial class ColumnFilterPanel : UserControl
    {
        private readonly List<FilterChoice> _all; // every value of the column; Shown holds the ones the search lets through

        public ColumnFilterPanel(IReadOnlyList<TableFilterValue> values)
        {
            _all = [.. values.Select(value => new FilterChoice(value))];
            foreach (FilterChoice choice in _all) choice.PropertyChanged += Choice_PropertyChanged;
            InitializeComponent();
            Filter(string.Empty);
        }

        public ObservableCollection<FilterChoice> Shown { get; } = [];

        // the ticked values, or null when every value is ticked
        public Action<IReadOnlyList<string>?>? Apply { get; set; }

        public Action? Close { get; set; } // closes the flyout around the column filter

        // shows the values whose name holds the search text; the count beside a name is not searched
        private void Filter(string search)
        {
            Shown.Clear();
            foreach (FilterChoice choice in _all.Where(choice => choice.Name.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase))) Shown.Add(choice);
            UpdateAllBox();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Filter(SearchBox.Text);

        // "Select all": ticks or clears the values the search shows
        private void AllBox_Click(object sender, RoutedEventArgs e)
        {
            bool value = AllBox.IsChecked == true;
            foreach (FilterChoice choice in Shown) choice.IsSelected = value;
        }

        private void Choice_PropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateAllBox();

        // "Select all" is ticked when every shown value is, empty when none is, half ticked between;
        // OK is off while no value at all is ticked
        private void UpdateAllBox()
        {
            int ticked = Shown.Count(choice => choice.IsSelected);
            AllBox.IsChecked = ticked == 0 ? false : ticked == Shown.Count ? true : null;
            OkButton.IsEnabled = _all.Any(choice => choice.IsSelected);
        }

        // OK: hands the ticked values to Apply, or null when every value is ticked, and closes the flyout
        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            Apply?.Invoke(_all.All(choice => choice.IsSelected) ? null : _all.Where(choice => choice.IsSelected).Select(choice => choice.Value).ToList());
            Close?.Invoke();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e) => Close?.Invoke();
    }
}
