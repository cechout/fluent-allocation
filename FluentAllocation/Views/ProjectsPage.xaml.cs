using System;
using System.Linq;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Views
{
    // the open projects as tabs; cached, so the tabs survive a visit to the help or the settings
    public sealed partial class ProjectsPage : Page
    {
        // === fields ===

        private const string StartTitle = "Start";


        public ProjectsPage()
        {
            this.InitializeComponent();
            Tabs.Loaded += (_, _) =>
            {
                TakeBackLeftGap();
                if (Find(Tabs, "TabContainerGrid") is FrameworkElement strip) strip.SizeChanged += (_, _) => SetStripHeight(strip.ActualHeight);
            };
            AddStartTab();
        }


        // === events ===

        // the name of the selected tab, for the window title; empty for a start tab
        public static event Action<string>? SelectedNameChanged;

        public static string SelectedName { get; private set; } = string.Empty;

        // the height of the tab strip, where the content layer of the window starts under the tabs
        public static event Action<double>? StripHeightChanged;

        public static double StripHeight { get; private set; } = 40; // until measured: the 8 on top and a 32 high tab

        private static void SetStripHeight(double height)
        {
            if (height <= 0 || height == StripHeight) return;
            StripHeight = height;
            StripHeightChanged?.Invoke(height);
        }


        // === tabs ===

        // a start page on a session of its own; the tab becomes the project once one is opened there
        private void AddStartTab()
        {
            var session = new ProjectSession(SettingsService.Instance);

            // --- workaround: a selected tab loses its sides and foot curves to layout rounding ---
            // rounded to whole pixels a tab can come out a fraction narrower than its template wants (100 for 100.16 at
            // 175 percent), and the clip that follows cuts off everything drawn outside it: the sides of a selected tab
            // lie 1 out and the curves at its foot 4 (seen here, no public issue found); the tab itself is not rounded,
            // what is inside it still is
            var tab = new TabViewItem
            {
                Header = StartTitle,
                IconSource = new FontIconSource { Glyph = "\uE80F" },
                Content = new Border { Child = new StartPage(session) },
                Tag = session,
                UseLayoutRounding = false
            };
            session.Opened += () => ShowProject(tab, session);
            Tabs.TabItems.Add(tab);
            Tabs.SelectedItem = tab;
        }

        // the project goes into the tab it was opened from; one that is open in another tab already moves there and
        // the start tab closes, so a file is never open twice
        private void ShowProject(TabViewItem tab, ProjectSession session)
        {
            TabViewItem? other = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(item =>
                item != tab && item.Tag is ProjectSession open && open.IsOpen
                && string.Equals(open.FilePath, session.FilePath, StringComparison.OrdinalIgnoreCase));
            if (other != null)
            {
                Tabs.SelectedItem = other;
                Tabs.TabItems.Remove(tab);
                return;
            }

            // --- workaround: the content of a selected tab does not follow a new Content ---
            // the TabView takes the content of a tab into its presenter when the tab is selected, and keeps showing the
            // old one after Content changes (seen here, no public issue found); the tab keeps one Border and its
            // child is swapped instead
            if (tab.Content is Border host && host.Child is not ProjectPage) host.Child = new ProjectPage(session);
            tab.Header = session.Name;
            tab.IconSource = new FontIconSource { Glyph = "\uE8A5" };
            ToolTipService.SetToolTip(tab, session.FilePath);
            if (ReferenceEquals(Tabs.SelectedItem, tab)) UpdateSelectedName();
        }

        // closing the last tab leaves a start tab, so the page is never empty; a project is saved after every change,
        // so nothing is lost
        private void Close(TabViewItem tab)
        {
            Tabs.TabItems.Remove(tab);
            if (Tabs.TabItems.Count == 0) AddStartTab();
        }

        private void Tabs_AddTabButtonClick(TabView sender, object args) => AddStartTab();

        private void Tabs_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args) => Close(args.Tab);

        private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelectedName();

        private void UpdateSelectedName()
        {
            SelectedName = Tabs.SelectedItem is TabViewItem { Tag: ProjectSession { IsOpen: true } session } ? session.Name : string.Empty;
            SelectedNameChanged?.Invoke(SelectedName);
        }


        // === keyboard ===

        private void NewTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            AddStartTab();
            args.Handled = true;
        }

        private void CloseTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (Tabs.SelectedItem is TabViewItem tab) Close(tab);
            args.Handled = true;
        }

        private void NextTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => MoveSelection(1, args);

        private void PreviousTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => MoveSelection(-1, args);

        private void MoveSelection(int step, KeyboardAcceleratorInvokedEventArgs args)
        {
            int count = Tabs.TabItems.Count;
            if (count > 0) Tabs.SelectedIndex = ((Tabs.SelectedIndex + step) % count + count) % count;
            args.Handled = true;
        }


        // === private helpers ===

        // the strip keeps a column of 2 before the tabs, and both it and the list of tabs start with a piece of their
        // line, which would stick out over the rounded corner of the page; all taken back, so the tabs start after the
        // corner
        private void TakeBackLeftGap()
        {
            if (Find(Tabs, "TabContainerGrid") is Grid grid && grid.ColumnDefinitions.Count > 0) grid.ColumnDefinitions[0].MinWidth = 0;
            if (Find(Tabs, "LeftBottomBorderLine") is UIElement line) line.Visibility = Visibility.Collapsed;
            if (Find(Tabs, "TabListView") is DependencyObject list && Find(list, "LeftBottomBorderLine") is UIElement listLine) listLine.Visibility = Visibility.Collapsed;
        }

        private static FrameworkElement? Find(DependencyObject parent, string name)
        {
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement element && element.Name == name) return element;
                if (Find(child, name) is FrameworkElement inner) return inner;
            }
            return null;
        }
    }
}
