using System;
using System.Linq;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.Views;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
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
            this.SetTitleBar(AppTitleBar);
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


        // the layer starts under the tab strip of the projects: no line on top, the strip draws it, and no corner, the
        // first tab stands on the edge; elsewhere it is the stock layer from the top
        private void ShowContentLayer(double stripHeight)
        {
            ContentLayer.Margin = new Thickness(0, stripHeight, 0, 0);
            ContentLayer.BorderThickness = stripHeight > 0 ? new Thickness(1, 0, 0, 0) : new Thickness(1, 1, 0, 0);
            ContentLayer.CornerRadius = stripHeight > 0 ? new CornerRadius(0) : new CornerRadius(8, 0, 0, 0);
        }

        private void ShowProjectName(string name)
        {
            AppTitleText.Text = name.Length > 0 ? $"{name} · Fluent Allocation" : "Fluent Allocation";
            this.Title = AppTitleText.Text;
        }


        // === title bar ===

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
