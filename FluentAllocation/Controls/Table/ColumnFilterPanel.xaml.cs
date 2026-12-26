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
    // a value in the filter list, with the label the box shows
    public sealed partial class FilterChoice : ObservableObject
    {
        public FilterChoice(TableFilterValue value)
        {
            Value = value.Value;
            Label = value.Value.Length == 0 ? $"(Empty)  {value.Count}" : $"{value.Value}  {value.Count}";
            IsSelected = value.IsSelected;
        }

        public string Value { get; }

        public string Label { get; }

        [ObservableProperty]
        public partial bool IsSelected { get; set; }
    }

    // the filter of one column; OK hands the ticked values to Apply, Cancel and a light dismiss leave the filter alone
    public sealed partial class ColumnFilterPanel : UserControl
    {
        private readonly List<FilterChoice> _all;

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

        public Action? Close { get; set; }

        private void Filter(string search)
        {
            Shown.Clear();
            foreach (FilterChoice choice in _all.Where(choice => choice.Label.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase))) Shown.Add(choice);
            UpdateAllBox();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Filter(SearchBox.Text);

        // ticks or clears the values the search shows
        private void AllBox_Click(object sender, RoutedEventArgs e)
        {
            bool value = AllBox.IsChecked == true;
            foreach (FilterChoice choice in Shown) choice.IsSelected = value;
        }

        private void Choice_PropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateAllBox();

        private void UpdateAllBox()
        {
            int ticked = Shown.Count(choice => choice.IsSelected);
            AllBox.IsChecked = ticked == 0 ? false : ticked == Shown.Count ? true : null;
            OkButton.IsEnabled = _all.Any(choice => choice.IsSelected);
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            Apply?.Invoke(_all.All(choice => choice.IsSelected) ? null : _all.Where(choice => choice.IsSelected).Select(choice => choice.Value).ToList());
            Close?.Invoke();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e) => Close?.Invoke();
    }
}
