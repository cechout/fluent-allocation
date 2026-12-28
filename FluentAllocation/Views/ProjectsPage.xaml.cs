using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace FluentAllocation.Views
{
    // the tabs at the top of the window: the open projects, start pages, the help and the settings
    public sealed partial class ProjectsPage : Page
    {
        // === fields ===

        private const string StartTitle = "Start";
        private const double CaptionGap = 40; // free strip before the caption buttons to drag the window, as in Files

        private const string SourceHelpTag = "SourceHelp";
        private const string InputHelpTag = "InputHelp";
        private const string SettingsTag = "Settings";

        // the title of a help or settings page, placed like the file title of a project
        private const string PageTitlePadding = "16,12,16,0";
        private const double PageTitleHeight = 32; // the height of the undo and redo buttons beside a file title
        private const string PageTitleMargin = "8,0,8,0";


        // the scroll viewer of the tab strip and the part of it that shows the tabs, from its template
        private ScrollViewer? _tabScroller;
        private FrameworkElement? _tabView;

        private bool _restoring; // the saved tabs are opened again, which saves nothing until they are all there


        // === constructor ===

        public ProjectsPage()
        {
            this.InitializeComponent();
            Tabs.Loaded += (_, _) =>
            {
                if (Find(Tabs, "TabContainerGrid") is FrameworkElement strip) strip.SizeChanged += (_, _) => StripChanged?.Invoke();
                if (_tabScroller != null || Find(Tabs, "TabListView") is not FrameworkElement list) return;
                _tabScroller = Find(list, "ScrollViewer") as ScrollViewer;
                _tabView = _tabScroller != null ? Find(_tabScroller, "ScrollContentPresenter") : null;
                // a click on the tab that is selected already changes no selection, but a cut one still scrolls; only
                // a click on a tab, or the scroll arrows of the strip, which sit in the list too, would scroll back
                list.AddHandler(TappedEvent, new TappedEventHandler((_, args) =>
                {
                    if (IsOnTab(args.OriginalSource as DependencyObject)) RevealSelected();
                }), handledEventsToo: true);
            };
            StripFooter.SizeChanged += (_, _) => StripChanged?.Invoke();
            RestoreTabs();
        }


        // === events ===

        // the name of the selected tab, for the window title; empty for a start tab
        public static event Action<string>? SelectedNameChanged;

        public static string SelectedName { get; private set; } = string.Empty;

        // the strip changed its size or its tabs, so the window sets its drag area again
        public event Action? StripChanged;


        // === title bar ===

        // the room the caption buttons take on the right, in view units; the strip keeps it and the drag gap free
        public void SetCaptionInset(double inset) => CaptionGapColumn.Width = new GridLength(inset + CaptionGap);

        // the foot of the strip, from the top of the window: the height of the drag area
        public double StripBottom(UIElement root) =>
            Find(Tabs, "TabContainerGrid") is FrameworkElement strip
                ? strip.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, strip.ActualHeight)).Y
                : 0;

        // what takes clicks in the strip: the tabs with the add button, the help and the settings; the rest moves the window
        public IEnumerable<FrameworkElement> StripControls()
        {
            if (Find(Tabs, "TabListView") is FrameworkElement list) yield return list;
            if (Find(Tabs, "AddButton") is FrameworkElement add) yield return add;
            yield return HelpButton;
            yield return SettingsButton;
        }


        // === tabs ===

        // a start page on a session of its own; the tab becomes the project once one is opened there
        private TabViewItem AddStartTab()
        {
            var session = new ProjectSession(SettingsService.Instance);

            // --- workaround: a selected tab loses its sides and foot curves to layout rounding ---
            // problem: rounded to whole pixels a tab can come out a fraction narrower than its template wants (100 for
            // 100.16 at 175 percent), and the clip that follows cuts off everything drawn outside it: the sides of a
            // selected tab lie 1 out and the curves at its foot 4
            // seen here, no public issue found
            // fix: the tab itself is not rounded; what is inside it still is
            var tab = new TabViewItem
            {
                Header = StartTitle,
                IconSource = new FontIconSource { Glyph = "\uE80F" },
                Content = LayerHost(new StartPage(session)),
                Tag = session,
                UseLayoutRounding = false
            };
            session.Opened += () =>
            {
                ShowProject(tab, session);
                SaveTabs();
            };
            session.Renamed += () =>
            {
                tab.Header = session.Name;
                ToolTipService.SetToolTip(tab, session.FilePath);
                if (ReferenceEquals(Tabs.SelectedItem, tab)) UpdateSelectedName();
                SaveTabs();
            };
            Tabs.TabItems.Add(tab);
            Tabs.SelectedItem = tab;
            return tab;
        }


        // === saved tabs ===

        // the tabs of the last session, in their order and with the one selected; a project whose file is gone
        // leaves no tab, one that does not open any more stays a start tab with the reason
        private void RestoreTabs()
        {
            _restoring = true;
            IReadOnlyList<TabData> saved = SettingsService.Instance.Tabs;
            TabViewItem? selected = null;
            for (int index = 0; index < saved.Count; index++)
            {
                TabViewItem? tab = RestoreTab(saved[index]);
                // a selected tab that is gone hands the selection to the next one that came back
                if (index >= SettingsService.Instance.SelectedTab && selected == null) selected = tab;
            }
            if (Tabs.TabItems.Count == 0) AddStartTab();
            Tabs.SelectedItem = selected != null && Tabs.TabItems.Contains(selected) ? selected : Tabs.TabItems[^1];
            _restoring = false;
            SaveTabs();
        }

        private TabViewItem? RestoreTab(TabData saved)
        {
            switch (saved.Kind)
            {
                case TabKind.Project:
                    if (saved.Path == null || !File.Exists(saved.Path)) return null;
                    TabViewItem tab = AddStartTab();
                    ((StartPage)((Border)tab.Content).Child).ViewModel.OpenFile(saved.Path);
                    // a project open in a tab before closes this one and goes there
                    return Tabs.TabItems.Contains(tab) ? tab : Tabs.SelectedItem as TabViewItem;
                case TabKind.Start:
                    return AddStartTab();
                default:
                    ShowPageTab(saved.Kind);
                    return Tabs.SelectedItem as TabViewItem;
            }
        }

        // written on every change, so the tabs survive a crash too
        private void SaveTabs()
        {
            if (_restoring) return;
            SettingsService.Instance.SaveTabs(Tabs.TabItems.OfType<TabViewItem>().Select(DataOf), Tabs.SelectedIndex);
        }

        private static TabData DataOf(TabViewItem tab) => tab.Tag switch
        {
            ProjectSession { IsOpen: true, FilePath: string path } => new TabData { Kind = TabKind.Project, Path = path },
            SourceHelpTag => new TabData { Kind = TabKind.SourceHelp },
            InputHelpTag => new TabData { Kind = TabKind.InputHelp },
            SettingsTag => new TabData { Kind = TabKind.Settings },
            _ => new TabData { Kind = TabKind.Start }
        };

        private void Tabs_TabItemsChanged(TabView sender, Windows.Foundation.Collections.IVectorChangedEventArgs args) => SaveTabs();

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
            // problem: the TabView takes the content of a tab into its presenter when the tab is selected, and keeps
            // showing the old one after Content changes
            // seen here, no public issue found
            // fix: the tab keeps one Border and its child is swapped instead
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

        private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSelectedName();
            StripChanged?.Invoke();
            RevealSelected();
            SaveTabs();
        }

        // scrolls the strip exactly as far as it takes to show the selected tab whole, as the Files app does, and not
        // at all while it is whole already; after the layout, so a tab just added has its place
        private void RevealSelected()
        {
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (Tabs.SelectedItem is not TabViewItem tab || !tab.IsLoaded || _tabScroller is not ScrollViewer strip || _tabView is not FrameworkElement view) return;

                double left = tab.TransformToVisual(view).TransformPoint(default).X;
                double right = left + tab.ActualWidth;
                double offset = strip.HorizontalOffset;
                if (left < 0) offset += left;
                else if (right > view.ActualWidth) offset += right - view.ActualWidth;
                else return;
                strip.ChangeView(Math.Max(0, offset), null, null);
            });
        }

        // the help and the settings open in a tab of their own, once; a second click moves to it
        private void ShowPageTab(string tag, string title, string glyph, Func<UIElement> page)
        {
            TabViewItem? open = Tabs.TabItems.OfType<TabViewItem>().FirstOrDefault(item => Equals(item.Tag, tag));
            if (open == null)
            {
                open = new TabViewItem
                {
                    Header = title,
                    IconSource = new FontIconSource { Glyph = glyph },
                    Content = PageHost(title, page()),
                    Tag = tag,
                    UseLayoutRounding = false // see AddStartTab
                };
                Tabs.TabItems.Add(open);
            }
            Tabs.SelectedItem = open;
        }

        // a page of its own under its title, in line with the title of a project
        private static Grid PageHost(string title, UIElement page)
        {
            var host = (Grid)XamlReader.Load($$"""
                <Grid xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                      Background="{ThemeResource LayerOnMicaBaseAltFillColorDefaultBrush}">
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto" />
                        <RowDefinition Height="*" />
                    </Grid.RowDefinitions>
                    <Grid Height="{{PageTitleHeight}}" Margin="{{PageTitlePadding}}">
                        <TextBlock Margin="{{PageTitleMargin}}" VerticalAlignment="Center" Style="{ThemeResource SubtitleTextBlockStyle}" />
                    </Grid>
                </Grid>
                """);
            ((TextBlock)((Grid)host.Children[0]).Children[0]).Text = title;
            Grid.SetRow((FrameworkElement)page, 1);
            host.Children.Add(page);
            return host;
        }

        private void SourceHelp_Click(object sender, RoutedEventArgs e) => ShowPageTab(TabKind.SourceHelp);

        private void InputHelp_Click(object sender, RoutedEventArgs e) => ShowPageTab(TabKind.InputHelp);

        private void Settings_Click(object sender, RoutedEventArgs e) => ShowPageTab(TabKind.Settings);

        private void ShowPageTab(TabKind kind)
        {
            switch (kind)
            {
                case TabKind.SourceHelp:
                    ShowPageTab(SourceHelpTag, "Source workbook", "\uE897", () => new SourceHelpPage());
                    break;
                case TabKind.InputHelp:
                    ShowPageTab(InputHelpTag, "Input", "\uE897", () => new InputHelpPage());
                    break;
                case TabKind.Settings:
                    ShowPageTab(SettingsTag, "Settings", "\uE713", () => new SettingsPage());
                    break;
            }
        }

        private void UpdateSelectedName()
        {
            SelectedName = Tabs.SelectedItem is TabViewItem { Tag: ProjectSession { IsOpen: true } session } ? session.Name : string.Empty;
            SelectedNameChanged?.Invoke(SelectedName);
        }


        // === dropped files ===

        // a project file opens, a workbook or csv files import; the cursor names which (a tab dragged in the strip
        // carries no files and is left to the strip)
        private async void Page_DragOver(object sender, DragEventArgs e)
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            DragOperationDeferral deferral = e.GetDeferral();
            List<string> paths = await DroppedPaths(e.DataView);
            if (paths.Any(IsProjectFile))
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                e.DragUIOverride.Caption = "Open";
            }
            else if (paths.Any(IsSourceFile))
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                e.DragUIOverride.Caption = "Import";
            }
            else e.AcceptedOperation = DataPackageOperation.None;
            deferral.Complete();
        }

        // each project in a tab of its own, the sources into one import; the selected start tab takes the first, and
        // a tab opened for an import that is called off closes again
        private async void Page_Drop(object sender, DragEventArgs e)
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            DragOperationDeferral deferral = e.GetDeferral();
            List<string> paths = await DroppedPaths(e.DataView);
            deferral.Complete();

            foreach (string path in paths.Where(IsProjectFile)) StartTab(out _).OpenFile(path);

            List<string> sources = [.. paths.Where(IsSourceFile)];
            if (sources.Count == 0) return;
            StartViewModel start = StartTab(out TabViewItem tab, out bool added);
            await start.ImportFilesAsync(sources);
            if (added && tab.Tag is ProjectSession { IsOpen: false } && Tabs.TabItems.Contains(tab)) Close(tab);
        }

        private StartViewModel StartTab(out TabViewItem tab) => StartTab(out tab, out _);

        // the selected tab if it shows the start page, otherwise a new start tab
        private StartViewModel StartTab(out TabViewItem tab, out bool added)
        {
            added = !(Tabs.SelectedItem is TabViewItem { Content: Border { Child: StartPage } });
            if (added) AddStartTab();
            tab = (TabViewItem)Tabs.SelectedItem;
            return ((StartPage)((Border)tab.Content).Child).ViewModel;
        }

        private static async Task<List<string>> DroppedPaths(DataPackageView data)
        {
            if (!data.Contains(StandardDataFormats.StorageItems)) return [];
            IReadOnlyList<IStorageItem> items = await data.GetStorageItemsAsync();
            return [.. items.OfType<StorageFile>().Select(file => file.Path).Where(path => path.Length > 0)];
        }

        private static bool IsProjectFile(string path) => Path.GetExtension(path).Equals(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase);

        private static bool IsSourceFile(string path) => ImportViewModel.IsWorkbookFile(path) || ImportViewModel.IsCsvFile(path);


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

        // the page under the tabs on the layer the selected tab has, as a theme resource so it follows a theme switch
        private static Border LayerHost(UIElement child)
        {
            var host = (Border)XamlReader.Load("""
                <Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                        Background="{ThemeResource LayerOnMicaBaseAltFillColorDefaultBrush}" />
                """);
            host.Child = child;
            return host;
        }

        private static bool IsOnTab(DependencyObject? element)
        {
            for (; element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (element is TabViewItem) return true;
            }
            return false;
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
