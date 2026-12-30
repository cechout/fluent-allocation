using Microsoft.UI.Xaml;

namespace FluentAllocation.Controls
{
    // --- workaround: a ContentDialog does not take the theme of its window ---
    // a dialog lives in the popup root beside the window content, so the theme MainWindow sets on its content never
    // reaches it and it keeps the theme the app started in (a dark dialog over the light app, seen in a test run);
    // For hands it the theme the window content shows
    public static class DialogTheme
    {
        public static ElementTheme For(XamlRoot? xamlRoot) =>
            xamlRoot?.Content is FrameworkElement root ? root.ActualTheme : ElementTheme.Default;
    }
}
