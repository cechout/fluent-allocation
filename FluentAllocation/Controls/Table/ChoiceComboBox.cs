using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the choice editor of a table: a combo box whose items that cannot be picked are listed disabled
    // (a style setter cannot bind IsEnabled of an item container, so it is set as the container is prepared)
    public sealed partial class ChoiceComboBox : ComboBox
    {
        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            if (element is ComboBoxItem container) container.IsEnabled = item is not TableChoice { IsEnabled: false };
        }
    }
}
