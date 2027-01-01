using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Controls
{
    // reaches a part inside the template of a platform control, which has no member for it
    public static class VisualTree
    {
        // the first element called name under parent, in visual tree order; null without one
        public static FrameworkElement? FindNamed(DependencyObject parent, string name)
        {
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement element && element.Name == name) return element;
                if (FindNamed(child, name) is FrameworkElement inner) return inner;
            }
            return null;
        }
    }
}
