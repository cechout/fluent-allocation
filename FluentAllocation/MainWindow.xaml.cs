using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.Views;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.Graphics;
using WinUIEx;

namespace FluentAllocation
{
    // the app shell:
    // the tabs fill the window with their strip in the title bar, as in the Files app; the window sets the drag area
    // around them and owns the theme, since that reaches the caption buttons beyond the page
    public sealed partial class MainWindow : Window
    {
        // === fields ===

        // --- window size ---
        // in DIP; a landscape start that fits a 1366 by 768 screen with the taskbar, a first cut
        private const double StartWidth = 1024;
        private const double StartHeight = 700;
        private const double MinWidth = 600;
        private const double MinHeight = 400;

        private const string AppName = "Fluent Allocation";

        private readonly WindowManager _windowManager;


        // === constructor ===

        public MainWindow()
        {
            // the pickers need the window, and the first start tab asks for them while the tabs are built
            App.FileDialogs = new FileDialogService(AppWindow.Id);

            this.InitializeComponent();
            this.AppWindow.SetIcon("Assets\\Icon\\Icon.ico");

            // the window is named after the project of the selected tab, for the taskbar and Alt+Tab
            ProjectsPage.SelectedNameChanged += ShowProjectName;
            ShowProjectName(ProjectsPage.SelectedName);

            // the tab strip is the title bar; transparent caption buttons, so the Mica shows through
            AppWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
            AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
            AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            TabsPage.StripChanged += SetDragRegion;
            TabsPage.SizeChanged += (_, _) => SetDragRegion();
            TabsPage.Loaded += (_, _) => TabsPage.XamlRoot.Changed += (_, _) => SetDragRegion();

            ApplyTheme(SettingsService.Instance.AppTheme);
            SettingsService.Instance.ThemeChanged += ApplyTheme;

            _windowManager = WindowManager.Get(this);
            _windowManager.MinWidth = MinWidth;
            _windowManager.MinHeight = MinHeight;
            RestorePlacement();
            AppWindow.Closing += (_, _) => SavePlacement();
        }

        // project files from Explorer, each in a tab of its own, or the tab that has it open already
        public void OpenFiles(IReadOnlyList<string> paths) => TabsPage.OpenFiles(paths);

        // a later start of the app shows this window again, also from the taskbar
        public void BringToFront()
        {
            if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
            Activate();
        }

        private void ShowProjectName(string name) => this.Title = name.Length > 0 ? $"{name} · {AppName}" : AppName;


        // === placement ===

        // the window comes back where it closed, with the bounds it had before it was maximized; the first start, or a
        // saved size that makes no sense, gets the start size; SetWindowPlacement moves a window that would lie off
        // every screen (its monitor gone) back onto one by itself
        private void RestorePlacement()
        {
            if (SettingsService.Instance.Window is not WindowData saved || saved.Right <= saved.Left || saved.Bottom <= saved.Top)
            {
                this.SetWindowSize(StartWidth, StartHeight);
                return;
            }

            var placement = new NativeMethods.WindowPlacement
            {
                Length = Marshal.SizeOf<NativeMethods.WindowPlacement>(),
                ShowCommand = NativeMethods.ShowHide, // the bounds only; Activate shows the window
                NormalPosition = new NativeMethods.Rect { Left = saved.Left, Top = saved.Top, Right = saved.Right, Bottom = saved.Bottom }
            };
            IntPtr handle = this.GetWindowHandle();
            NativeMethods.SetWindowPlacement(handle, ref placement);
            if (saved.IsMaximized && AppWindow.Presenter is OverlappedPresenter presenter) presenter.Maximize();
        }

        // a window closed while minimized comes back as it was before it was minimized
        private void SavePlacement()
        {
            var placement = new NativeMethods.WindowPlacement { Length = Marshal.SizeOf<NativeMethods.WindowPlacement>() };
            if (!NativeMethods.GetWindowPlacement(this.GetWindowHandle(), ref placement)) return;

            bool maximized = placement.ShowCommand == NativeMethods.ShowMaximized
                || (placement.ShowCommand == NativeMethods.ShowMinimized && (placement.Flags & NativeMethods.RestoreToMaximized) != 0);
            NativeMethods.Rect bounds = placement.NormalPosition;
            SettingsService.Instance.SaveWindow(new WindowData { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom, IsMaximized = maximized });
        }

        private static class NativeMethods
        {
            public const int ShowHide = 0; // SW_HIDE
            public const int ShowMinimized = 2; // SW_SHOWMINIMIZED
            public const int ShowMaximized = 3; // SW_SHOWMAXIMIZED
            public const int RestoreToMaximized = 2; // WPF_RESTORETOMAXIMIZED

            [StructLayout(LayoutKind.Sequential)]
            public struct Rect
            {
                public int Left, Top, Right, Bottom;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct Point
            {
                public int X, Y;
            }

            // WINDOWPLACEMENT; the normal position is in workspace coordinates, both ways
            [StructLayout(LayoutKind.Sequential)]
            public struct WindowPlacement
            {
                public int Length;
                public int Flags;
                public int ShowCommand;
                public Point MinPosition;
                public Point MaxPosition;
                public Rect NormalPosition;
            }

            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool GetWindowPlacement(IntPtr handle, ref WindowPlacement placement);

            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetWindowPlacement(IntPtr handle, ref WindowPlacement placement);
        }


        // === title bar ===

        // the whole strip down to its foot moves the window, as in the Files app, except where it takes clicks: the tabs,
        // the add button and the settings; set by hand rather than through SetTitleBar, which left the
        // caption region empty here (read back from InputNonClientPointerSource, cause not found)
        private void SetDragRegion()
        {
            if (TabsPage.XamlRoot is not { } root || TabsPage.ActualWidth <= 0) return;

            double scale = root.RasterizationScale;
            TabsPage.SetCaptionInset(AppWindow.TitleBar.RightInset / scale);

            int height = (int)Math.Round(TabsPage.StripBottom(TabsPage) * scale);
            int width = Math.Max(0, (int)Math.Round(TabsPage.ActualWidth * scale) - AppWindow.TitleBar.RightInset);
            var source = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
            source.SetRegionRects(NonClientRegionKind.Caption, [new RectInt32(0, 0, width, height)]);

            RectInt32[] controls = [.. TabsPage.StripControls().Where(control => control.ActualWidth > 0).Select(control =>
            {
                Rect bounds = control.TransformToVisual(TabsPage).TransformBounds(new Rect(0, 0, control.ActualWidth, control.ActualHeight));
                return new RectInt32((int)Math.Round(bounds.X * scale), (int)Math.Round(bounds.Y * scale),
                    (int)Math.Round(bounds.Width * scale), (int)Math.Round(bounds.Height * scale));
            })];
            source.SetRegionRects(NonClientRegionKind.Passthrough, controls);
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
