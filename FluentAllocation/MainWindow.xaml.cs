using System;
using System.Linq;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.Views;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;
using Windows.Graphics;
using WinUIEx;

namespace FluentAllocation
{
    // the app shell:
    // the navigation pane, the page header and the Frame every page is shown in; it also owns the theme, since that reaches the
    // caption buttons beyond the page
    public sealed partial class MainWindow : Window
    {
        // === fields ===

        // --- window size ---
        // in DIP; a landscape start that fits a 1366 by 768 screen with the taskbar, a first cut
        private const double StartWidth = 1024;
        private const double StartHeight = 700;
        private const double MinWidth = 600;
        private const double MinHeight = 400;

        // --- title bar ---
        private const double TitleBarDeactivatedOpacity = 0.5; // TitleBarDeactivatedOpacity of the WinUI TitleBar
        private const double TabFootGap = 2; // from the end of the page corner to the foot of the first tab, measured

        private readonly WindowManager _windowManager;


        // === constructor ===

        public MainWindow()
        {
            this.InitializeComponent();
            this.AppWindow.SetIcon("Assets\\Icon\\Icon.ico");

            // the pickers need the window, and the first page asks for them while it is built
            App.FileDialogs = new FileDialogService(AppWindow.Id);

            NavigationViewItem projectsItem = NavView.MenuItems.OfType<NavigationViewItem>().First(item => (string)item.Tag == "Projects");
            ShowPage(projectsItem);
            NavView.SelectedItem = projectsItem;

            // the window is named after the project of the selected tab
            ProjectsPage.SelectedNameChanged += ShowProjectName;
            ProjectsPage.StripHeightChanged += height =>
            {
                if (MainFrame.CurrentSourcePageType == typeof(ProjectsPage)) ShowContentLayer(height);
            };
            ShowProjectName(ProjectsPage.SelectedName);

            // our own title bar in the client area; transparent caption buttons, so the Mica shows through
            AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
            AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            AppTitleBar.SizeChanged += (_, _) => SetDragRegion();
            AppTitleBar.Loaded += (_, _) => AppTitleBar.XamlRoot.Changed += (_, _) => SetDragRegion();
            this.Activated += MainWindow_Activated;

            ApplyTheme(SettingsService.Instance.AppTheme);
            SettingsService.Instance.ThemeChanged += ApplyTheme;

            _windowManager = WindowManager.Get(this);
            _windowManager.MinWidth = MinWidth;
            _windowManager.MinHeight = MinHeight;
            this.SetWindowSize(StartWidth, StartHeight);
        }


        // === navigation ===

        private void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            ShowPage(args.InvokedItemContainer);
        }

        private static Type? PageForTag(string? itemTag)
        {
            return itemTag switch
            {
                "Projects" => typeof(ProjectsPage),
                "SourceHelp" => typeof(SourceHelpPage),
                "InputHelp" => typeof(InputHelpPage),
                "Settings" => typeof(SettingsPage),
                _ => null
            };
        }

        // shows the page of a navigation item under the items label
        private void ShowPage(NavigationViewItemBase item)
        {
            Type? page = PageForTag(item.Tag?.ToString());

            // a second click on the item already shown would navigate the page onto itself
            if (page == null || MainFrame.CurrentSourcePageType == page) return;

            PageTitle.Text = item.Content?.ToString();
            bool projects = page == typeof(ProjectsPage);
            PageHeader.Visibility = projects ? Visibility.Collapsed : Visibility.Visible;
            ShowContentLayer(projects ? ProjectsPage.StripHeight : 0);
            MainFrame.Navigate(page, null, new SuppressNavigationTransitionInfo());
        }


        // the layer starts at the foot of the tab strip of the projects, on the row of its line: no line of its own on
        // top, the strip draws it, and ContentEdge carries the left side with the corner and the line on to where the
        // foot of the first tab begins; elsewhere it is the stock layer from the top
        private void ShowContentLayer(double stripHeight)
        {
            bool underTabs = stripHeight > 0;
            double top = underTabs ? stripHeight - 1 : 0;
            ContentLayer.Margin = new Thickness(0, top, 0, 0);
            ContentLayer.BorderThickness = underTabs ? new Thickness(0) : new Thickness(1, 1, 0, 0);
            ContentEdge.Margin = new Thickness(0, top, 0, 0);
            ContentEdge.Width = ContentLayer.CornerRadius.TopLeft + TabFootGap;
            ContentEdge.Visibility = underTabs ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ShowProjectName(string name)
        {
            AppTitleText.Text = name.Length > 0 ? $"{name} · Fluent Allocation" : "Fluent Allocation";
            this.Title = AppTitleText.Text;
        }


        // === title bar ===

        // --- workaround: the title bar takes no drag area from SetTitleBar ---
        // with this window SetTitleBar(AppTitleBar) leaves the caption region empty, so the window cannot be moved from
        // its title bar until a later navigation puts the default 27 high region of the system there (read back from
        // InputNonClientPointerSource; cause not found); the bar sets its own region instead, left of the caption buttons
        private void SetDragRegion()
        {
            if (AppTitleBar.XamlRoot is not { } root || AppTitleBar.ActualWidth <= 0) return;

            double scale = root.RasterizationScale;
            Rect bounds = AppTitleBar.TransformToVisual(null).TransformBounds(new Rect(0, 0, AppTitleBar.ActualWidth, AppTitleBar.ActualHeight));
            int left = (int)Math.Round(bounds.X * scale);
            int width = Math.Max(0, (int)Math.Round(bounds.Width * scale) - AppWindow.TitleBar.RightInset);
            var caption = new RectInt32(left, (int)Math.Round(bounds.Y * scale), width, (int)Math.Round(bounds.Height * scale));
            InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(NonClientRegionKind.Caption, [caption]);
        }

        // the bar dims while another window is active, as the WinUI TitleBar does
        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            double opacity = args.WindowActivationState == WindowActivationState.Deactivated ? TitleBarDeactivatedOpacity : 1;

            AppTitleText.Opacity = opacity;
            AppTitleIcon.Opacity = opacity;
        }


        // === theming ===

        // applies a theme to the content and the caption buttons; (those only follow PreferredTheme)
        private void ApplyTheme(AppTheme theme)
        {
            if (this.Content is FrameworkElement rootElement)
            {
                rootElement.RequestedTheme = theme switch
                {
                    AppTheme.Light => ElementTheme.Light,
                    AppTheme.Dark => ElementTheme.Dark,
                    _ => ElementTheme.Default
                };
            }

            AppWindow.TitleBar.PreferredTheme = theme switch
            {
                AppTheme.Light => TitleBarTheme.Light,
                AppTheme.Dark => TitleBarTheme.Dark,
                _ => TitleBarTheme.UseDefaultAppMode
            };
        }
    }
}
