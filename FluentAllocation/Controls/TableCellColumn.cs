using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WinUI.TableView;

namespace FluentAllocation.Controls
{
    // a column of the participant table: shows one cell of each row and edits it in the text box or the editable
    // combo box of its editing template
    public sealed partial class TableCellColumn : TableViewTemplateColumn
    {
        public int CellIndex { get; init; }

        // the editor is filled here and writes back only when the edit is committed, so Esc leaves the cell as
        // it was; an editable combo box also drops a bound text whenever its items arrive after it
        protected override object? PrepareCellForEdit(TableViewCell cell, RoutedEventArgs routedEvent)
        {
            TableCell? data = CellOf(cell.Row?.Content);
            string text = data?.Text ?? "";
            switch (EditorOf(cell))
            {
                case TextBox box:
                    box.Text = text;
                    box.SelectAll();
                    box.Focus(FocusState.Programmatic);
                    break;
                case ComboBox combo:
                    combo.Text = text;
                    combo.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(PassEditKeys), true);
                    combo.Focus(FocusState.Programmatic);
                    break;
            }
            return text;
        }

        protected override void EndCellEditing(TableViewCell cell, object? dataItem, TableViewEditAction editAction, object? uneditedValue)
        {
            if (editAction != TableViewEditAction.Commit || CellOf(dataItem) is not TableCell data) return;

            data.Text = EditorOf(cell) switch
            {
                TextBox box => box.Text,
                ComboBox combo => combo.Text,
                _ => data.Text
            };
        }

        // --- workaround: an editable combo box keeps Enter and Esc ---
        // it marks both handled (Enter takes the typed text over, Esc reverts it), so the table never sees them and
        // the edit stays open; once the combo box is done with a key and its list is closed, the key goes on up to
        // the table, which commits or cancels the edit as it does for a text box
        private static void PassEditKeys(object sender, KeyRoutedEventArgs e)
        {
            if (sender is ComboBox { IsDropDownOpen: false } && e.Key is VirtualKey.Enter or VirtualKey.Escape)
            {
                e.Handled = false;
            }
        }

        private TableCell? CellOf(object? dataItem)
        {
            return dataItem is ParticipantRow row && CellIndex < row.Cells.Count ? row.Cells[CellIndex] : null;
        }

        private static FrameworkElement? EditorOf(TableViewCell cell)
        {
            return (cell.Content as ContentControl)?.ContentTemplateRoot as FrameworkElement;
        }
    }
}
