using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentAllocation.Controls;
using FluentAllocation.Distribution;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace FluentAllocation.Views
{
    // the tabs:
    // the tab strip in the title bar and the page of the selected tab under it
    // - tab: a project, a start page, the settings page or the "How the Allocation Works" page
    // - add-button and Ctrl+T: a new tab on the start page, which becomes the project opened there
    // - settings-button: opens the settings page in a tab of its own, once
    // - update pill: shows while an update waits and opens the update dialog
    // - saved tabs: written on every change and opened again at the next start
    // - dropped files: a project file opens in a tab, a workbook or csv files open the import dialog
    //
    // for the window:
    // - the name of the project in the selected tab, for the window title
    // - the foot of the tab strip and what takes clicks in it, for the drag area
    public sealed partial class ProjectsPage : Page
    {
        // === fields ===

        private const string StartTitle = "Start"; // the text of a tab on the start page
        private const double CaptionGap = 40; // free strip before the caption buttons to drag the window, as in Files

        // --- tab tags ---
        // the Tag of the tab of the settings page and of the "How the Allocation Works" page;
        // a tab on the start page or with a project carries its ProjectSession
        private const string SettingsTag = "Settings";
        private const string ExplainTag = "Explain";

        // --- page title ---
        // placed like the file title of a project page
        private const string PageTitlePadding = "16,12,16,0"; // the page padding left and right, 12 under the tab strip
        private const double PageTitleHeight = 32; // as high as the undo-button and the redo-button beside a file title
        private const string PageTitleMargin = "8,0,8,0"; // as far in as the text of a file title in its button

        // --- tab strip, from the template of the TabView ---
        private FrameworkElement? _tabStrip; // the tab strip, whose foot ends the drag area
        private ScrollViewer? _tabScroller; // the scroll viewer of the tab strip
        private FrameworkElement? _tabView; // the part of _tabScroller that shows the tabs

        private bool _restoring; // the saved tabs are opened again, which saves nothing until they are all there


        // === constructor ===

        public ProjectsPage()
        {
            this.InitializeComponent();
            Tabs.Loaded += (_, _) =>
            {
                // the tab strip changed its size: the window sets the drag area again
                if (_tabStrip == null && VisualTree.FindNamed(Tabs, "TabContainerGrid") is FrameworkElement strip)
                {
                    _tabStrip = strip;
                    strip.SizeChanged += (_, _) => StripChanged?.Invoke();
                }
                if (_tabScroller != null || VisualTree.FindNamed(Tabs, "TabListView") is not FrameworkElement list) return;
                _tabScroller = VisualTree.FindNamed(list, "ScrollViewer") as ScrollViewer;
                _tabView = _tabScroller != null ? VisualTree.FindNamed(_tabScroller, "ScrollContentPresenter") : null;
                // a click on a tab scrolls it into view whole:
                // a click on the tab that is selected already changes no selection, but a cut tab still scrolls;
                // only a click on a tab counts, or the scroll arrows of the tab strip, which sit in the list too,
                // would scroll back
                // (registered with handledEventsToo, so a click that a tab marked handled still arrives)
                list.AddHandler(TappedEvent, new TappedEventHandler((_, args) =>
                {
                    if (IsOnTab(args.OriginalSource as DependencyObject)) RevealSelected();
                }), handledEventsToo: true);
            };
            // the strip footer changed its size: the window sets the drag area again
            StripFooter.SizeChanged += (_, _) => StripChanged?.Invoke();

            // update pill: follows the update service for as long as the window lives
            UpdateService.Instance.UpdateStateChanged += ShowUpdatePill;
            ShowUpdatePill();

            RestoreTabs();
        }


        // === events ===

        // --- window title ---
        // the name of the project in the selected tab; empty for a tab without a project
        public static event Action<string>? SelectedNameChanged;
        public static string SelectedName { get; private set; } = string.Empty;

        public event Action? StripChanged; // the tab strip changed its size or its selected tab; the window sets the drag area again


        // === drag area ===

        // strip footer:
        // keeps the room of the caption buttons and the CaptionGap before it free
        // inset: the room the caption buttons take on the right, in view units
        public void SetCaptionInset(double inset) => CaptionGapColumn.Width = new GridLength(inset + CaptionGap);

        // the foot of the tab strip, from the top of root: the height of the drag area;
        // 0 while the tab strip has no template yet
        public double StripBottom(UIElement root) =>
            _tabStrip is FrameworkElement strip
                ? strip.TransformToVisual(root).TransformPoint(new Windows.Foundation.Point(0, strip.ActualHeight)).Y
                : 0;

        // what takes clicks in the tab strip: the tabs, the add-button, the settings-button and the update pill while it shows
        // (the rest of the tab strip moves the window)
        public IEnumerable<FrameworkElement> StripControls()
        {
            if (VisualTree.FindNamed(Tabs, "TabListView") is FrameworkElement list) yield return list;
            if (VisualTree.FindNamed(Tabs, "AddButton") is FrameworkElement add) yield return add;
            yield return SettingsButton;
            if (UpdatePillButton.Visibility == Visibility.Visible) yield return UpdatePillButton;
        }


        // === update pill ===

        // shows the update pill while an update waits, with the version it would install:
        // "v2.2.0", or "Update" for a store update GitHub cannot name
        private void ShowUpdatePill()
        {
            UpdateService service = UpdateService.Instance;

            string versionLabel = UpdateService.VersionLabel(service.Latest?.Version);
            UpdatePillText.Text = versionLabel.Length > 0 ? versionLabel : "Update";
            AutomationProperties.SetName(UpdatePillButton, versionLabel.Length > 0 ? $"Update to {versionLabel}" : "Update");

            UpdatePillButton.Visibility = service.IsUpdateAvailable ? Visibility.Visible : Visibility.Collapsed;

            // the drag area takes the update pill back in once it is gone
            StripChanged?.Invoke();
        }

        // the update pill got its size: the window cuts it out of the drag area
        private void UpdatePillButton_SizeChanged(object sender, SizeChangedEventArgs e) => StripChanged?.Invoke();

        // update pill: opens the update dialog
        private async void UpdatePillButton_Click(object sender, RoutedEventArgs e)
        {
            await UpdateDialog.ShowAsync(XamlRoot, UpdateService.Instance.Latest);
        }


        // === start tab ===

        // adds a tab on the start page, on a session of its own, and selects it;
        // the tab becomes the project once one is opened on its start page
        // (see ShowProject)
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
            // a project was created or opened on the start page: the tab shows it
            session.Opened += () =>
            {
                ShowProject(tab, session);
                SaveTabs();
            };
            // the project file has a new name: the tab, its tooltip and the window title follow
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

        // opens the saved tabs again, in their order and with the one selected:
        // - a project whose file is gone: leaves no tab
        // - a project that does not open: stays a tab on the start page, whose error bar says why
        // - no tab came back: a tab on the start page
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

        // opens one saved tab again and answers the tab it shows in; null for a project whose file is gone
        private TabViewItem? RestoreTab(TabData saved)
        {
            switch (saved.Kind)
            {
                case TabKind.Project:
                    if (saved.Path == null || !File.Exists(saved.Path)) return null;
                    TabViewItem tab = AddStartTab();
                    StartOf(tab).OpenFile(saved.Path);
                    // a project that another tab has open already closes this tab and selects that one
                    return Tabs.TabItems.Contains(tab) ? tab : Tabs.SelectedItem as TabViewItem;
                case TabKind.Start:
                    return AddStartTab();
                default:
                    ShowPageTab(saved.Kind);
                    return Tabs.SelectedItem as TabViewItem;
            }
        }

        // saves the tabs and which one is selected;
        // written on every change, so the tabs survive a crash too
        // (not while the saved tabs are opened again)
        private void SaveTabs()
        {
            if (_restoring) return;
            SettingsService.Instance.SaveTabs(Tabs.TabItems.OfType<TabViewItem>().Select(DataOf), Tabs.SelectedIndex);
        }

        // what is saved of a tab: its kind, and the path of its project;
        // a tab whose project did not open counts as a tab on the start page
        private static TabData DataOf(TabViewItem tab) => tab.Tag switch
        {
            ProjectSession { IsOpen: true, FilePath: string path } => new TabData { Kind = TabKind.Project, Path = path },
            SettingsTag => new TabData { Kind = TabKind.Settings },
            ExplainTag => new TabData { Kind = TabKind.Explain },
            _ => new TabData { Kind = TabKind.Start }
        };

        // tab strip: a tab was added, closed or moved, so the tabs are saved
        private void Tabs_TabItemsChanged(TabView sender, Windows.Foundation.Collections.IVectorChangedEventArgs args) => SaveTabs();


        // === tabs ===

        // shows a project in the tab it was opened from: its project page, its name, its icon and its path as the tooltip;
        // a project that another tab has open already selects that tab and closes this one, so a file is never open twice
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
            // showing that content after Content changes
            // seen here, no public issue found
            // fix: the tab keeps one Border and its child is swapped instead
            if (tab.Content is Border host && host.Child is not ProjectPage) host.Child = new ProjectPage(session);
            tab.Header = session.Name;
            tab.IconSource = new FontIconSource { Glyph = "\uE8A5" };
            ToolTipService.SetToolTip(tab, session.FilePath);
            if (ReferenceEquals(Tabs.SelectedItem, tab)) UpdateSelectedName();
        }

        // closes a tab;
        // closing the last tab leaves a tab on the start page, so the page is never empty
        // (a project is saved after every change, so nothing is lost)
        private void Close(TabViewItem tab)
        {
            Tabs.TabItems.Remove(tab);
            if (Tabs.TabItems.Count == 0) AddStartTab();
        }

        // add-button: adds a tab on the start page
        private void Tabs_AddTabButtonClick(TabView sender, object args) => AddStartTab();

        // tab strip: a tab asked to be closed
        private void Tabs_TabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args) => Close(args.Tab);

        // tab strip: another tab was selected:
        // the window title and the drag area follow, the tab scrolls into view whole and the tabs are saved
        private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateSelectedName();
            StripChanged?.Invoke();
            RevealSelected();
            SaveTabs();
        }

        // scrolls the tab strip exactly as far as it takes to show the selected tab whole, as the Files app does;
        // not at all while the selected tab is whole already
        //
        // runs after the layout, so a tab just added has its place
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


        // === settings page and "How the Allocation Works" page ===

        // opens a page in a tab of its own, once; asked for again, selects that tab
        // tag: tells the tab of the page from every other tab
        // page: builds the page, only while no tab has it open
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

        // the content of such a tab, on the fill of the selected tab:
        // first row: page title
        // second row: the page
        // (the page title stands where the file title of a project page stands)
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

        // settings-button: opens the settings page
        private void Settings_Click(object sender, RoutedEventArgs e) => ShowPageTab(TabKind.Settings);

        // opens the "How the Allocation Works" page, asked for from a step of a project
        public void ShowExplain() => ShowPageTab(TabKind.Explain);

        // opens the page of a tab kind that holds no project; nothing for the other kinds
        private void ShowPageTab(TabKind kind)
        {
            switch (kind)
            {
                case TabKind.Settings:
                    ShowPageTab(SettingsTag, "Settings", "\uE713", () => new SettingsPage());
                    break;
                case TabKind.Explain:
                    ShowPageTab(ExplainTag, "How the Allocation Works", "\uE946", () => new ExplainPage());
                    break;
            }
        }


        // === window title ===

        // tells the window the name of the project in the selected tab; empty for a tab without a project
        private void UpdateSelectedName()
        {
            SelectedName = Tabs.SelectedItem is TabViewItem { Tag: ProjectSession { IsOpen: true } session } ? session.Name : string.Empty;
            SelectedNameChanged?.Invoke(SelectedName);
        }


        // === dropped files ===

        // files are dragged over the page: the cursor names what a drop does
        // - a project file among them: "Open"
        // - else a workbook or a csv file among them: "Import"
        // - neither: no drop
        // (a tab dragged in the tab strip carries no files and is left to the tab strip)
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

        // files were dropped onto the page:
        // - project files: each opens in a tab of its own; the selected tab takes the first while it shows the start page
        // - a workbook and csv files: all of them fill one import dialog
        // (a tab added for an import that is called off closes again)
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

        // opens project files from Explorer, each in a tab as if dropped
        public void OpenFiles(IEnumerable<string> paths)
        {
            foreach (string path in paths.Where(IsProjectFile)) StartTab(out _).OpenFile(path);
        }

        // --- the tab a file opens in ---
        // the view model of its start page: the selected tab while it shows the start page, otherwise a new tab
        // added: the tab was added for the file
        private StartViewModel StartTab(out TabViewItem tab) => StartTab(out tab, out _);

        private StartViewModel StartTab(out TabViewItem tab, out bool added)
        {
            added = !(Tabs.SelectedItem is TabViewItem { Content: Border { Child: StartPage } });
            if (added) AddStartTab();
            tab = (TabViewItem)Tabs.SelectedItem;
            return StartOf(tab);
        }

        // the view model of the start page a tab shows
        private static StartViewModel StartOf(TabViewItem tab) => ((StartPage)((Border)tab.Content).Child).ViewModel;

        // the paths of the dropped files; a folder and a file without a path are left out
        private static async Task<List<string>> DroppedPaths(DataPackageView data)
        {
            if (!data.Contains(StandardDataFormats.StorageItems)) return [];
            IReadOnlyList<IStorageItem> items = await data.GetStorageItemsAsync();
            return [.. items.OfType<StorageFile>().Select(file => file.Path).Where(path => path.Length > 0)];
        }

        private static bool IsProjectFile(string path) => Path.GetExtension(path).Equals(ProjectFile.Extension, StringComparison.OrdinalIgnoreCase);

        // a workbook or a csv file, which the import dialog reads
        private static bool IsSourceFile(string path) => ImportViewModel.IsWorkbookFile(path) || ImportViewModel.IsCsvFile(path);


        // === shortcuts ===

        // Ctrl+T: adds a tab on the start page
        private void NewTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            AddStartTab();
            args.Handled = true;
        }

        // Ctrl+W: closes the selected tab
        private void CloseTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (Tabs.SelectedItem is TabViewItem tab) Close(tab);
            args.Handled = true;
        }

        // Ctrl+Tab: selects the next tab
        private void NextTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => MoveSelection(1, args);

        // Ctrl+Shift+Tab: selects the tab before
        private void PreviousTab_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => MoveSelection(-1, args);

        // selects the tab step places on, around the ends of the tab strip:
        // the last of 4 tabs, step 1   → the first
        // the first of 4 tabs, step -1 → the last
        private void MoveSelection(int step, KeyboardAcceleratorInvokedEventArgs args)
        {
            int count = Tabs.TabItems.Count;
            if (count > 0) Tabs.SelectedIndex = ((Tabs.SelectedIndex + step) % count + count) % count;
            args.Handled = true;
        }


        // === private helpers ===

        // the host of a page under the tab strip: a Border on the fill of the selected tab
        // (read from markup, so the fill is a theme resource and follows a theme switch)
        private static Border LayerHost(UIElement child)
        {
            var host = (Border)XamlReader.Load("""
                <Border xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                        Background="{ThemeResource LayerOnMicaBaseAltFillColorDefaultBrush}" />
                """);
            host.Child = child;
            return host;
        }

        // element lies in a tab
        private static bool IsOnTab(DependencyObject? element)
        {
            for (; element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (element is TabViewItem) return true;
            }
            return false;
        }
    }
}
