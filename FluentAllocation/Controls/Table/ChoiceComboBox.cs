using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the choice editor:
    // a combo box that lists the choices that cannot be picked disabled
    // (a style setter cannot bind IsEnabled of a ComboBoxItem, so it is set as the container is prepared)
    public sealed partial class ChoiceComboBox : ComboBox
    {
        private Border? _popupBorder; // the border of the list, from the template
        private const double OverlayRadius = 8; // the OverlayCornerRadius of the platform, should the lookup miss it

        public ChoiceComboBox()
        {
            // --- workaround: the list of the choice editor loses its rounded corners ---
            // problem: with its items templated and their containers styled, the list of this combo box opens with
            // square corners (seen here; the stock combo box keeps OverlayCornerRadius), no public issue found
            // fix: the radius is set on the border of the list each time it opens, once the platform is done with it
            DropDownOpened += (_, _) =>
            {
                RoundList();
                DispatcherQueue.TryEnqueue(RoundList);
            };
        }

        protected override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _popupBorder = GetTemplateChild("PopupBorder") as Border;
        }

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            if (element is ComboBoxItem container) container.IsEnabled = item is not TableChoice { IsEnabled: false };
        }

        // gives the list the OverlayCornerRadius of the platform
        private void RoundList()
        {
            if (_popupBorder == null) return;
            _popupBorder.CornerRadius = Application.Current.Resources.TryGetValue("OverlayCornerRadius", out object radius) && radius is CornerRadius corners
                ? corners
                : new CornerRadius(OverlayRadius);
        }
    }
}
