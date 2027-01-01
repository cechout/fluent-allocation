using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using FluentAllocation.Controls;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using FluentAllocation.ViewModels.Table;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace FluentAllocation.Views
{
    // the project page:
    // shows one project in its tab, on the session of that tab
    // - file title: becomes the title editor on a click, which renames the project file
    // - steps: show the step chosen, which slides in from its side
    // - top bars: build their menus and move their buttons into the more menu as the room shrinks
    // - Lottery step: builds the crowded list, takes the focus off its number boxes, asks about the options set by hand
    // - Result step: builds the value tiles, sizes the view switch and the details pane, copies the seed
    // - keys of the page: Ctrl+Z, Ctrl+Y and Ctrl+V
    public sealed partial class ProjectPage : Page
    {
        // === constants ===

        // --- top bars ---
        private const double SearchGap = 8; // between a bar and its search box

        // --- steps ---
        // a step chosen slides in from its side, as a frame slides in a page
        // (first cut, not measured against the frame)
        private const float StepSlide = 120; // how far out it starts
        private static readonly TimeSpan StepSlideDuration = TimeSpan.FromMilliseconds(300);

        // --- Lottery step ---
        private const double CrowdedNameMaxWidth = 320; // crowded list; a longer option name ends in the ellipsis (first cut)
        private const double RunAreaHeight = 72; // run area; page padding 16 + allocate-button 40 + page padding 16 (first cut)

        // --- details pane ---
        private const double DetailsMinWidth = 200; // the width it starts at (first cut)
        private const double DetailsMaxShare = 0.5; // of the width of the Result step

        // --- result hint and result foot ---
        private const double FactInset = 7.4; // result hint; on the line of the title of the choice bar
        private const int CopiedCheckTime = 1500; // ms the copy-seed-button shows its check (first cut)

        // --- value tiles ---
        // as the mockup draws them (first cut)
        private const double TileGap = 8;
        private static readonly Thickness TilePadding = new(12, 10, 12, 12);
        private const double TileValueGap = 2; // from the name down to the value
        private const double UnitBaselineShift = 2; // lifts the smaller unit onto the baseline of the value
        private const double TileMinWidth = 150; // narrower than this, the value tiles go into more rows (first cut)


        // === fields ===

        private int _shownStep = -1; // the step shown; -1 before the first

        // the more menu of each top bar
        private readonly CommandBarOverflow _participantOverflow;
        private readonly CommandBarOverflow _optionOverflow;
        private readonly CommandBarOverflow _resultOverflow;
        private readonly Dictionary<AppBarButton, MenuFlyout> _menus = []; // the menu of each bar button that opens one

        public ProjectViewModel ViewModel { get; }


        // === constructor ===

        public ProjectPage(ProjectSession session)
        {
            ViewModel = new ProjectViewModel(session, App.FileDialogs, views: SettingsService.Instance);
            this.InitializeComponent();
            RunArea.Height = RunAreaHeight;

            // Lottery step: a number box lets go of the focus on Enter or Esc, and a press beside the controls takes it away,
            // so the caret is never stuck in the number box;
            // registered with handledEventsToo: the number box marks Enter handled itself, so the page would never see it otherwise
            OptionsPerParticipantBox.AddHandler(KeyDownEvent, new KeyEventHandler(LotteryNumber_KeyDown), true);
            FixedSeedBox.AddHandler(KeyDownEvent, new KeyEventHandler(LotteryNumber_KeyDown), true);
            LotteryScroller.AddHandler(PointerPressedEvent, new PointerEventHandler(LotteryScroller_PointerPressed), true);
            LotteryScroller.LostFocus += (_, _) => LotteryScroller.IsTabStop = false;

            // top bars: the room of a bar is its column, the row of the top bar without the search box and the spacing before it
            _participantOverflow = new CommandBarOverflow(ParticipantCommands, () => ParticipantTopBarGrid.ActualWidth - ParticipantSearch.ActualWidth - SearchGap);
            _optionOverflow = new CommandBarOverflow(OptionCommands, () => OptionTopBarGrid.ActualWidth - OptionSearch.ActualWidth - SearchGap);
            _resultOverflow = new CommandBarOverflow(ResultCommands, () => ResultTopBarGrid.ActualWidth - ResultParticipantSearch.ActualWidth - SearchGap);

            // details pane: starts at its least width, or at the width of the last drag, which is kept across restarts;
            // it grows to the left, so the details splitter drags a negative width
            DetailsPane.Width = SettingsService.Instance.DetailsWidth is double kept && kept >= DetailsMinWidth ? kept : DetailsMinWidth;
            DetailsGrip.CurrentWidth = () => -DetailsPane.Width;
            DetailsGrip.Resize = width => DetailsPane.Width = ClampDetails(-width);
            DetailsGrip.Ended = () => SettingsService.Instance.DetailsWidth = DetailsPane.Width;

            foreach (CommandBarOverflow overflow in new[] { _participantOverflow, _optionOverflow, _resultOverflow }) overflow.Placing += PlaceMenuButton;
            MenuButton(ParticipantColumnsButton, menu => FillColumns(menu, ViewModel.ParticipantTable.Table));
            MenuButton(GroupButton, FillGroup);
            MenuButton(OptionColumnsButton, menu => FillColumns(menu, ViewModel.OptionTable.Table));
            ViewModel.AskKeepByHand = AskKeepByHandAsync;
            MenuButton(ResultGroupButton, FillResultGroup);
            MenuButton(ExportButton, FillExport);

            // tables: each stands under the column header over its groups, which sorts, filters and sizes the columns of them all
            ParticipantTables.CountText = count => count == 1 ? "1 participant" : $"{count} participants";
            ParticipantTables.Header = ParticipantHeader;
            ParticipantTables.Model = ParticipantHeader.Model = ViewModel.ParticipantTable.Table;
            OptionTables.CountText = count => count == 1 ? "1 option" : $"{count} options";
            OptionTables.Header = OptionHeader;
            OptionTables.Model = OptionHeader.Model = ViewModel.OptionTable.Table;
            ResultParticipantTables.CountText = ParticipantTables.CountText;
            ResultParticipantTables.Header = ResultParticipantHeader;
            ResultParticipantTables.Model = ResultParticipantHeader.Model = ViewModel.Result.ParticipantTable;
            ResultOptionTables.CountText = OptionTables.CountText;
            ResultOptionTables.Header = ResultOptionHeader;
            ResultOptionTables.Model = ResultOptionHeader.Model = ViewModel.Result.OptionTable;

            ViewModel.PropertyChanged += ViewModel_PropertyChanged;
            // "Group by" of both top bars: names the column the table is grouped by as it is called at the moment;
            // set once here, since a restored view groups before the page exists,
            // and again when the table is grouped by another column or that column is renamed
            FollowGroupColumn(ViewModel.ParticipantTable.Table, UpdateGroupLabel);
            FollowGroupColumn(ViewModel.Result.ParticipantTable, UpdateResultGroupLabel);
            ViewModel.Result.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ResultViewModel.Tiles)) ShowTiles();
                if (e.PropertyName == nameof(ResultViewModel.View)) ShowResultView();
            };
            DetailsToggle.SizeChanged += (_, _) => ShowResultView();
            ShowResultView();
            ViewModel.OptionTable.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(OptionTableViewModel.Crowded)) ShowCrowded();
            };
            ShowTiles();
            ShowCrowded();
            ShowStep(ViewModel.SelectedStepIndex);
        }


        // === file title row ===

        // file title name: what a screen reader calls the file title, "Rename" and the name of the project file
        public string RenameName(string name) => $"Rename {name}";

        // file title click:
        // shows the title editor in its place, as wide as the file title at least, with the name selected
        private void TitleButton_Click(object sender, RoutedEventArgs e)
        {
            TitleEditor.Text = ViewModel.Name;
            TitleEditor.Width = Math.Max(TitleEditor.MinWidth, TitleButton.ActualWidth);
            TitleEditor.Visibility = Visibility.Visible;
            TitleButton.Visibility = Visibility.Collapsed;
            TitleEditor.UpdateLayout(); // a control that was collapsed takes no focus before its first layout
            TitleEditor.Focus(FocusState.Programmatic);
            TitleEditor.SelectAll();
        }

        // title editor keys: Enter renames, Esc keeps the name
        private void TitleEditor_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter) EndRename(true);
            else if (e.Key == Windows.System.VirtualKey.Escape) EndRename(false);
            else return;
            e.Handled = true;
        }

        // title editor focus: leaving the title editor renames, unless the rename problem is open
        private void TitleEditor_LostFocus(object sender, RoutedEventArgs e)
        {
            if (TitleEditor.Visibility == Visibility.Visible && !RenameProblem.IsOpen) EndRename(true);
        }

        // title editor:
        // ends the renaming and brings the file title back, under the new name where rename is set;
        // a name the project file cannot take keeps the title editor open, with the reason in the rename problem under it
        private void EndRename(bool rename)
        {
            string? problem = rename ? ViewModel.Rename(TitleEditor.Text) : null;
            if (problem != null)
            {
                RenameProblem.Subtitle = problem;
                RenameProblem.IsOpen = true;
                TitleEditor.Focus(FocusState.Programmatic);
                return;
            }
            RenameProblem.IsOpen = false;
            TitleEditor.Visibility = Visibility.Collapsed;
            TitleButton.Visibility = Visibility.Visible;
            TitleButton.Focus(FocusState.Programmatic);
        }


        // === steps ===

        // steps click: tells the view model the step chosen, which comes back through ViewModel_PropertyChanged
        private void Steps_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
        {
            int index = sender.Items.IndexOf(sender.SelectedItem);
            if (index >= 0) ViewModel.SelectedStepIndex = index;
        }

        // steps event:
        // the view model changed its step: the steps and the step shown follow
        // (a run that succeeds moves on to the Result step, a project loaded goes back to the Participants step)
        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ProjectViewModel.SelectedStepIndex)) ShowStep(ViewModel.SelectedStepIndex);
        }

        // step shown: selects the step at index in the steps and shows it in place of the three others
        private void ShowStep(int index)
        {
            index = Math.Clamp(index, 0, Steps.Items.Count - 1);
            if (Steps.SelectedItem != Steps.Items[index]) Steps.SelectedItem = Steps.Items[index];
            UIElement[] panels = [ParticipantsPanel, OptionsPanel, LotteryPanel, ResultPanel];
            for (int step = 0; step < panels.Length; step++) panels[step].Visibility = step == index ? Visibility.Visible : Visibility.Collapsed;

            // the step the page opens on shows at once;
            // a step chosen after it slides in from the right going on, from the left going back
            if (_shownStep >= 0 && _shownStep != index) SlideIn(panels[index], index > _shownStep ? 1 : -1);
            _shownStep = index;
        }

        // step slide: the step glides from StepSlide beside its place into it, from the right (1) or the left (-1)
        private static void SlideIn(UIElement panel, int direction)
        {
            ElementCompositionPreview.SetIsTranslationEnabled(panel, true);
            Visual visual = ElementCompositionPreview.GetElementVisual(panel);
            Compositor compositor = visual.Compositor;
            Vector3KeyFrameAnimation slide = compositor.CreateVector3KeyFrameAnimation();
            slide.InsertKeyFrame(0, new Vector3(StepSlide * direction, 0, 0));
            slide.InsertKeyFrame(1, Vector3.Zero, compositor.CreateCubicBezierEasingFunction(new Vector2(0.1f, 0.9f), new Vector2(0.2f, 1)));
            slide.Duration = StepSlideDuration;
            visual.StartAnimation("Translation", slide);
        }


        // === Participants step ===

        // top bar:
        // its room changed: its buttons move between the bar and its more menu
        private void ParticipantTopBar_SizeChanged(object sender, SizeChangedEventArgs e) => _participantOverflow.Update();

        // "Add row": adds a participant at the end, with the name open to type
        private void AddParticipant_Click(object sender, RoutedEventArgs e)
        {
            TableRow row = ViewModel.ParticipantTable.Table.AddRow();
            ParticipantTables.EditCell(row, 1);
        }

        // "Add priority": adds one more priority column
        private void AddPriority_Click(object sender, RoutedEventArgs e) => ViewModel.AddPriority();

        // "Add attribute": adds an attribute column, its column title open for a name
        private void AddAttribute_Click(object sender, RoutedEventArgs e)
        {
            string name = ViewModel.AddAttribute();
            if (ViewModel.ParticipantTable.Table.Columns.FirstOrDefault(column => column.Header == name) is TableColumn column) ParticipantTables.BeginRename(column);
        }

        // "Group by" menu: "None", or one of the attributes
        private void FillGroup(MenuFlyout menu)
        {
            TableModel table = ViewModel.ParticipantTable.Table;
            menu.Items.Add(GroupItem("None", null, table));
            foreach (TableColumn column in ViewModel.ParticipantTable.GroupColumns) menu.Items.Add(GroupItem(column.Header, column, table));
        }

        // "Group by": names the column the table is grouped by in its label:
        // grouped by an attribute "Team" → "Group by: Team"
        // not grouped                    → "Group by: None"
        private void UpdateGroupLabel()
        {
            GroupButton.Label = $"Group by: {ViewModel.ParticipantTable.Table.GroupColumn?.Header ?? "None"}";
        }

        // problem bar: shows as an error while a cell has an error, as a warning while there are warnings only
        public InfoBarSeverity ProblemSeverity(bool hasErrors) => hasErrors ? InfoBarSeverity.Error : InfoBarSeverity.Warning;

        // problem bar, previous: moves the current cell to the problem before it
        private void PreviousParticipantProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.ParticipantTable.Table, ParticipantTables, backwards: true);

        // problem bar, next: moves the current cell to the problem after it
        private void NextParticipantProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.ParticipantTable.Table, ParticipantTables, backwards: false);

        // foot, "Duplicate": duplicates the ticked rows
        private void DuplicateParticipants_Click(object sender, RoutedEventArgs e) => ViewModel.ParticipantTable.Table.DuplicateChecked();

        // foot, "Delete": deletes the ticked rows
        private void DeleteParticipants_Click(object sender, RoutedEventArgs e) => ViewModel.ParticipantTable.Table.RemoveChecked();


        // === Options step ===

        // top bar:
        // its room changed: its buttons move between the bar and its more menu
        private void OptionTopBar_SizeChanged(object sender, SizeChangedEventArgs e) => _optionOverflow.Update();

        // "Add row": adds an option at the end, with the name open to type
        private void AddOption_Click(object sender, RoutedEventArgs e)
        {
            TableRow row = ViewModel.OptionTable.Table.AddRow();
            OptionTables.EditCell(row, 1);
        }

        // problem bar, previous: moves the current cell to the problem before it
        private void PreviousOptionProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.OptionTable.Table, OptionTables, backwards: true);

        // problem bar, next: moves the current cell to the problem after it
        private void NextOptionProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.OptionTable.Table, OptionTables, backwards: false);

        // foot, "Duplicate": duplicates the ticked rows
        private void DuplicateOptions_Click(object sender, RoutedEventArgs e) => ViewModel.OptionTable.Table.DuplicateChecked();

        // foot, "Delete": deletes the ticked rows
        private void DeleteOptions_Click(object sender, RoutedEventArgs e) => ViewModel.OptionTable.Table.RemoveChecked();


        // === Lottery step ===

        // --- crowded list ---
        // crowded list margin and column spacing (first cut):
        // - left and right: 7.4, the inset of the texts of the seats bar over it
        // - top: 16, a section spacing under the legend of the seats bar
        // - column spacing: 24 between the name and the detail of a row
        private Thickness GetCrowdedMargin() => new(7.4, 16, 7.4, 0);
        private double GetCrowdedColumnGap() => 24;

        // builds the crowded list: one row per crowded option, the names in one column, so the details start on one line
        // (again whenever the crowded options change)
        private void ShowCrowded()
        {
            IReadOnlyList<CrowdedOption> crowded = ViewModel.OptionTable.Crowded;
            CrowdedRows.Children.Clear();
            CrowdedRows.RowDefinitions.Clear();
            if (CrowdedRows.ColumnDefinitions.Count == 0)
            {
                CrowdedRows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                CrowdedRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            var detailStyle = (Style)Resources["CrowdedDetailStyle"];
            for (int index = 0; index < crowded.Count; index++)
            {
                CrowdedRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var name = new TextBlock { Text = crowded[index].Name, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = CrowdedNameMaxWidth };
                var detail = new TextBlock { Text = crowded[index].Detail, Style = detailStyle };
                Grid.SetRow(name, index);
                Grid.SetRow(detail, index);
                Grid.SetColumn(detail, 1);
                CrowdedRows.Children.Add(name);
                CrowdedRows.Children.Add(detail);
            }
        }

        // --- sections of settings ---
        // the link "How the allocation works":
        // a click opens the "How the Allocation Works" page as a tab of the window this page is in
        private void Explain_Click(object sender, RoutedEventArgs e)
        {
            for (DependencyObject? element = this; element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (element is not ProjectsPage tabs) continue;
                tabs.ShowExplain();
                return;
            }
        }

        // seed box: enabled while no run is going and its switch is on
        public bool Both(bool first, bool second) => first && second;

        // --- focus of the number boxes ---
        // number box keys: Enter or Esc takes the focus off the number box
        private void LotteryNumber_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Escape) ReleaseLotteryFocus(FocusState.Keyboard);
        }

        // scroll area press:
        // a press that hits no control takes the focus off the number box it was in
        // (a settings card counts as no control, although it is a ButtonBase)
        private void LotteryScroller_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            for (DependencyObject? element = e.OriginalSource as DependencyObject; element != null && element != LotteryScroller; element = VisualTreeHelper.GetParent(element))
            {
                if (element is TextBox or ComboBox or ToggleSwitch or Slider or NumberBox or ScrollBar || element is ButtonBase and not CommunityToolkit.WinUI.Controls.SettingsCard) return;
            }
            ReleaseLotteryFocus(FocusState.Pointer);
        }

        // scroll area focus:
        // the scroll area of the step takes the focus, so the number box loses it;
        // it is a tab stop only while it holds the focus, and stops being one when the focus leaves it
        // (see the LostFocus handler in the constructor)
        private void ReleaseLotteryFocus(FocusState state)
        {
            LotteryScroller.IsTabStop = true;
            LotteryScroller.Focus(state);
        }

        // --- run area ---
        // allocate-button:
        // asks before a new run what happens to the options set by hand, which count participants have
        // - "Keep": they are reserved before the lottery draws the others
        // - "Discard": they are drawn again like everyone else
        // - "Cancel": no run
        private async Task<KeepByHand> AskKeepByHandAsync(int count)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                RequestedTheme = DialogTheme.For(XamlRoot),
                Title = count == 1 ? "Keep the change by hand?" : $"Keep the {count} changes by hand?",
                Content = count == 1
                    ? "One participant has an option set by hand. Keep reserves it before the lottery draws the others; Discard draws them again like everyone else."
                    : $"{count} participants have options set by hand. Keep reserves them before the lottery draws the others; Discard draws them again like everyone else.",
                PrimaryButtonText = "Keep",
                SecondaryButtonText = "Discard",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary
            };
            return await dialog.ShowAsync() switch
            {
                ContentDialogResult.Primary => KeepByHand.Keep,
                ContentDialogResult.Secondary => KeepByHand.Discard,
                _ => KeepByHand.Cancel
            };
        }


        // === Result step ===

        // top bar:
        // its room changed: its buttons move between the bar and its more menu
        private void ResultTopBar_SizeChanged(object sender, SizeChangedEventArgs e) => _resultOverflow.Update();

        // --- view switch ---
        // a segment was picked: the result shows the participants or the options
        private void ResultViewSegmented_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ResultViewSegmented.SelectedIndex >= 0) ViewModel.Result.View = ResultViewSegmented.SelectedIndex == 1 ? ResultView.Options : ResultView.Participants;
        }

        // selects the segment of the view shown, and makes the view switch as high as the box of the details-toggle
        private void ShowResultView()
        {
            ResultViewSegmented.SelectedIndex = ViewModel.Result.View == ResultView.Options ? 1 : 0;
            // the box a bar toggle shows is its inner border, 6 in from the top and the bottom of the button
            if (FindNamed(DetailsToggle, "AppBarToggleButtonInnerBorder") is not FrameworkElement { ActualHeight: > 0 } box) return;
            ResultViewSegmented.Height = box.ActualHeight;
            FillSegments(ResultViewSegmented, box.ActualHeight);
        }

        // --- workaround: segments that do not fill their control ---
        // problem: the toolkit Segmented sizes each segment to its content and draws its hover 3 in from the segment
        // (CommunityToolkit.WinUI.Controls.Segmented 8.3, SegmentedItem.xaml, PART_Hover and its margin converter),
        // so in a control taller than the content the selection and the hover leave a strip of the track free
        // fix: each segment takes the whole inner height and its hover the whole segment
        private static void FillSegments(CommunityToolkit.WinUI.Controls.Segmented segmented, double height)
        {
            foreach (CommunityToolkit.WinUI.Controls.SegmentedItem item in segmented.Items.OfType<CommunityToolkit.WinUI.Controls.SegmentedItem>())
            {
                item.Height = height; // the segments lie over the frame of the track, not inside it
                if (FindNamed(item, "PART_Hover") is FrameworkElement hover) hover.Margin = new Thickness(0);
                else item.Loaded += (_, _) => { if (FindNamed(item, "PART_Hover") is FrameworkElement late) late.Margin = new Thickness(0); };
            }
        }

        // --- revisit: view switch as two toggles ---
        // the view as two toggles, kept while the segmented control is tried (their Click handlers):
        //
        // private void ParticipantView_Click(object sender, RoutedEventArgs e)
        // {
        //     ViewModel.Result.View = ResultView.Participants;
        //     ParticipantViewToggle.IsChecked = true;
        // }
        //
        // private void OptionView_Click(object sender, RoutedEventArgs e)
        // {
        //     ViewModel.Result.View = ResultView.Options;
        //     OptionViewToggle.IsChecked = true;
        // }

        // --- menus of the top bar ---
        // "Group by" menu: "None", or one of the attributes
        private void FillResultGroup(MenuFlyout menu)
        {
            TableModel table = ViewModel.Result.ParticipantTable;
            menu.Items.Add(GroupItem("None", null, table));
            foreach (TableColumn column in ViewModel.Result.GroupColumns) menu.Items.Add(GroupItem(column.Header, column, table));
        }

        // "Group by": names the column the result is grouped by in its label, as in the Participants step
        private void UpdateResultGroupLabel()
        {
            ResultGroupButton.Label = $"Group by: {ViewModel.Result.ParticipantTable.GroupColumn?.Header ?? "None"}";
        }

        // "Export" menu: "Workbook" or "CSV files"
        private void FillExport(MenuFlyout menu)
        {
            menu.Items.Add(new MenuFlyoutItem { Text = "Workbook", Command = ViewModel.ExportWorkbookCommand, Icon = new FontIcon { Glyph = "\uE9F9" } });
            menu.Items.Add(new MenuFlyoutItem { Text = "CSV files", Command = ViewModel.ExportCsvCommand, Icon = new FontIcon { Glyph = "\uE8A5" } });
        }

        // --- column header and table ---
        // the column header and the table of a view show while there is a result and the view switch is on that view
        public Visibility ResultTableVisibility(bool hasResult, bool isView) => hasResult && isView ? Visibility.Visible : Visibility.Collapsed;

        // --- result hint and notice bars ---
        // result hint margin: FactInset left, top above
        public Thickness GetFactInset(double top) => new(FactInset, top, 0, 0);

        // notice bar of an export: an error where the export failed, else a success
        public InfoBarSeverity ExportSeverity(bool failed) => failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;

        // --- value tiles ---
        // builds the value tiles of the result: one card per tile, all as wide as each other and as tall as the tallest;
        // in a card the name stands in secondary caption text, under it the value in subtitle text with its unit in secondary body text
        private void ShowTiles() => ShowTiles(ResultTiles, ViewModel.Result.Tiles);

        // builds one card per tile into target and places them
        private void ShowTiles(Grid target, IReadOnlyList<ResultTile> tiles)
        {
            target.Children.Clear();
            target.ColumnSpacing = TileGap;
            target.RowSpacing = TileGap;
            var subtitle = (Style)Application.Current.Resources["SubtitleTextBlockStyle"];
            var card = (Style)Resources["TileStyle"];
            var label = (Style)Resources["TileLabelStyle"];
            var unit = (Style)Resources["TileUnitStyle"];

            foreach (ResultTile tile in tiles)
            {
                // the value, and its unit beside it, or under it whole when the tile is narrow
                Style valueStyle = tile.Enough switch
                {
                    true => (Style)Resources["TileValueEnoughStyle"],
                    false => (Style)Resources["TileValueShortStyle"],
                    null => subtitle
                };
                var value = new TileValuePanel { BaselineShift = UnitBaselineShift };
                value.Children.Add(new TextBlock { Style = valueStyle, Text = tile.Value });
                if (tile.Unit.Length > 0) value.Children.Add(new TextBlock { Style = unit, Text = tile.Unit, TextWrapping = TextWrapping.Wrap });

                var panel = new StackPanel { Spacing = TileValueGap };
                panel.Children.Add(new TextBlock { Style = label, Text = tile.Label, TextWrapping = TextWrapping.Wrap });
                panel.Children.Add(value);
                target.Children.Add(new Border { Style = card, Padding = TilePadding, Child = panel });
            }

            target.SizeChanged -= Tiles_SizeChanged;
            target.SizeChanged += Tiles_SizeChanged;
            PlaceTiles(target);
        }

        // the row of the value tiles changed its size: places them again
        private void Tiles_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceTiles((Grid)sender);

        // places the value tiles side by side in equal shares while each keeps TileMinWidth,
        // else in as few even rows as it takes:
        // 4 tiles, room for 3 → 2 rows of 2
        // 5 tiles, room for 3 → a row of 3, a row of 2
        private static void PlaceTiles(Grid target)
        {
            int count = target.Children.Count;
            if (count == 0) return;
            int fits = target.ActualWidth > 0 ? Math.Max(1, (int)((target.ActualWidth + TileGap) / (TileMinWidth + TileGap))) : count;
            int rows = (int)Math.Ceiling(count / (double)Math.Min(fits, count));
            int columns = (int)Math.Ceiling(count / (double)rows);
            if (target.ColumnDefinitions.Count != columns || target.RowDefinitions.Count != rows)
            {
                target.ColumnDefinitions.Clear();
                target.RowDefinitions.Clear();
                for (int column = 0; column < columns; column++) target.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                for (int row = 0; row < rows; row++) target.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            for (int index = 0; index < count; index++)
            {
                Grid.SetRow((FrameworkElement)target.Children[index], index / columns);
                Grid.SetColumn((FrameworkElement)target.Children[index], index % columns);
            }
        }

        // --- foot ---
        // counts: the rows of the view shown
        public string ResultStatus(bool participants, string participantStatus, string optionStatus) => participants ? participantStatus : optionStatus;

        // counts: the ticked rows of the view shown
        public string ResultChecked(bool participants, string participantChecked, string optionChecked) => participants ? participantChecked : optionChecked;

        // copy-seed-button:
        // copies the seed of the run to the clipboard and shows a check for CopiedCheckTime, as a copy button does
        private async void CopySeed_Click(object sender, RoutedEventArgs e)
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(ViewModel.Result.SeedText);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            CopySeedIcon.Glyph = "\uE73E"; // check
            await System.Threading.Tasks.Task.Delay(CopiedCheckTime);
            CopySeedIcon.Glyph = "\uE8C8"; // copy
        }

        // select-problems-button: ticks the rows with a problem, and only them
        private void SelectProblems_Click(object sender, RoutedEventArgs e) => ViewModel.Result.SelectProblems();

        // --- details pane ---
        // the details pane and the details splitter show while there is a result and the details-toggle is on
        public Visibility DetailsVisibility(bool hasResult, bool shows) => hasResult && shows ? Visibility.Visible : Visibility.Collapsed;

        // the Result step changed its size:
        // a narrower window takes the details pane down with it
        private void ResultPanel_SizeChanged(object sender, SizeChangedEventArgs e) => DetailsPane.Width = ClampDetails(DetailsPane.Width);

        // the width of the details pane in whole pixels: DetailsMinWidth at least, DetailsMaxShare of the Result step at most
        private double ClampDetails(double width) => Math.Round(Math.Clamp(width, DetailsMinWidth, Math.Max(DetailsMinWidth, ResultPanel.ActualWidth * DetailsMaxShare)));


        // === user interaction ===

        // --- keys of the page ---
        // Ctrl+Z: undo
        private void Undo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Run(ViewModel.UndoCommand, args);

        // Ctrl+Y, Ctrl+Shift+Z: redo
        private void Redo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Run(ViewModel.RedoCommand, args);

        // runs the undo or the redo command for its key;
        // not while a text box has the focus, which undoes its own typing
        private void Run(System.Windows.Input.ICommand command, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return;
            args.Handled = true;
            if (command.CanExecute(null)) command.Execute(null);
        }

        // Ctrl+V:
        // adds the copied rows at the end of the table of the Participants step or the Options step, so an empty table can be filled
        // (only outside the tables and text boxes; a table that has the focus pastes from its current cell)
        private async void Paste_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            TableModel? table = ViewModel.SelectedStepIndex switch
            {
                0 => ViewModel.ParticipantTable.Table,
                1 => ViewModel.OptionTable.Table,
                _ => null
            };
            if (table == null || FocusManager.GetFocusedElement(XamlRoot) is not DependencyObject focused || focused is TextBox || IsInTable(focused)) return;
            args.Handled = true;
            DataPackageView content = Clipboard.GetContent();
            if (content.Contains(StandardDataFormats.Text)) table.AppendRows(await content.GetTextAsync());
        }

        // whether element stands inside a data table
        private static bool IsInTable(DependencyObject element)
        {
            for (DependencyObject? current = element; current != null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            {
                if (current is DataTable) return true;
            }
            return false;
        }


        // === private helpers ===

        // --- menus of the top bars ---
        // makes button a bar button that opens a menu, which fill fills fresh each time it opens;
        // in the more menu of its bar the menu opens as a sub menu on hover (see PlaceMenuButton)
        private void MenuButton(AppBarButton button, Action<MenuFlyout> fill)
        {
            var menu = new MenuFlyout { ShouldConstrainToRootBounds = true };
            menu.Opening += (_, _) =>
            {
                menu.Items.Clear();
                fill(menu);
            };

            // --- workaround: a menu opened by an AppBarButton in a CommandBar has no background ---
            // problem: set as the Flyout of a bar button, the menu opens with its presenter transparent and the
            // acrylic backdrop of its popup never drawn, so the table shows through; the same menu opened with ShowAt
            // is whole; seen here (both popups carry a DesktopAcrylicBackdrop), no public issue found
            // fix: in the bar the menu opens from the Click of the button, and the chevron a button with a flyout
            // shows (the SubItemChevronPanel of its template) is made visible by hand each time the template is
            // loaded; only in the "more" menu is it the Flyout of the button (PlaceMenuButton), which opens it on hover
            _menus[button] = menu;
            button.Click += (_, _) =>
            {
                if (button.Flyout != null) return;
                menu.ShowAt(button, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
            };
            // a button collapsed when it loads has no template yet, so the chevron is shown again once it shows
            void ShowChevron()
            {
                if (button.Flyout == null && FindNamed(button, "SubItemChevronPanel") is UIElement chevron) chevron.Visibility = Visibility.Visible;
            }
            button.Loaded += (_, _) => ShowChevron();
            button.RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, ShowChevron));
        }

        // --- revisit: a combo box list under a bar button ---
        // tried 2026-12-29 for View and Group by and taken back, kept to come back to: in the bar the button opened
        // the list of a combo box laid exactly over it and hidden (Opacity 0; its list still shows), with the picked
        // item over the button; MenuButton took a Func<ButtonList> and its Click called OpenList before the menu, and
        // the boxes were kept in a Dictionary<AppBarButton, ComboBox> _lists
        //
        // // the items of the list a bar button opens, the one picked now, and what picking one does
        // private sealed record ButtonList(IReadOnlyList<string> Items, int Selected, Action<int> Pick);
        //
        // // opens the list of a combo box laid exactly over the button and hidden, so only its list shows, over the
        // // button with the picked item on it, as a combo box opens; false where the bar does not sit in a grid
        // private bool OpenList(AppBarButton button, ButtonList list)
        // {
        //     if (FindAncestor<CommandBar>(button) is not { Parent: Grid host }) return false;
        //     if (!_lists.TryGetValue(button, out ComboBox? box))
        //     {
        //         box = new ComboBox
        //         {
        //             Opacity = 0,
        //             IsHitTestVisible = false,
        //             IsTabStop = false,
        //             MinWidth = 0,
        //             HorizontalAlignment = HorizontalAlignment.Left,
        //             VerticalAlignment = VerticalAlignment.Top
        //         };
        //         box.DropDownClosed += (_, _) => button.Focus(FocusState.Programmatic);
        //         Grid.SetRowSpan(box, Math.Max(1, host.RowDefinitions.Count));
        //         Grid.SetColumnSpan(box, Math.Max(1, host.ColumnDefinitions.Count));
        //         host.Children.Add(box);
        //         _lists[button] = box;
        //     }
        //
        //     // filled fresh, the pick handled only once the list is up
        //     AutomationProperties.SetName(box, button.Label);
        //     box.SelectionChanged -= List_SelectionChanged;
        //     box.ItemsSource = list.Items;
        //     box.SelectedIndex = list.Selected;
        //     box.Tag = list;
        //     box.SelectionChanged += List_SelectionChanged;
        //
        //     Windows.Foundation.Point at = button.TransformToVisual(host).TransformPoint(default);
        //     box.Margin = new Thickness(at.X - host.Padding.Left, at.Y - host.Padding.Top, 0, 0);
        //     box.Width = button.ActualWidth;
        //     box.Height = button.ActualHeight;
        //     box.UpdateLayout();
        //     box.Focus(FocusState.Programmatic);
        //     box.IsDropDownOpen = true;
        //     return true;
        // }
        //
        // private static void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        // {
        //     if (sender is ComboBox { Tag: ButtonList list, SelectedIndex: >= 0 and var index }) list.Pick(index);
        // }
        //
        // private ButtonList ResultViewList() => new(["Participants", "Options"], ViewModel.Result.View == ResultView.Options ? 1 : 0,
        //     index => ViewModel.Result.View = index == 1 ? ResultView.Options : ResultView.Participants);
        //
        // // none, then the columns a table may be grouped by
        // private static ButtonList GroupList(TableModel table, IEnumerable<TableColumn> columns)
        // {
        //     List<TableColumn?> choices = [null, .. columns];
        //     return new([.. choices.Select(column => column?.Header ?? "None")], Math.Max(0, choices.IndexOf(table.GroupColumn)),
        //         index => table.GroupColumn = choices[index]);
        // }
        //
        // private static T? FindAncestor<T>(DependencyObject element) where T : DependencyObject
        // {
        //     for (DependencyObject? current = element; current != null; current = VisualTreeHelper.GetParent(current))
        //     {
        //         if (current is T found) return found;
        //     }
        //     return null;
        // }

        // a bar button with a menu is about to go into the bar or into the more menu:
        // - more menu: the menu becomes its Flyout, which the platform opens as a sub menu on hover
        // - bar: the Flyout goes, and the Click of the button opens the menu (see MenuButton)
        //
        // set before the button is added, since the platform makes a sub menu only of a button that has a Flyout at that moment
        // (the CommandBar template collapses AppBarButtonHasFlyoutChevronVisibility; set back on the button, the button finds it first)
        private void PlaceMenuButton(ICommandBarElement element, bool inMenu)
        {
            if (element is not AppBarButton button || !_menus.TryGetValue(button, out MenuFlyout? menu)) return;
            button.Flyout = inMenu ? menu : null;
            if (inMenu) button.Resources["AppBarButtonHasFlyoutChevronVisibility"] = Visibility.Visible;
            else button.Resources.Remove("AppBarButtonHasFlyoutChevronVisibility");
        }

        // "Columns" menu: a check per column to show or hide it; the last column shown cannot be hidden
        private static void FillColumns(MenuFlyout menu, TableModel table)
        {
            foreach (TableColumn column in table.Columns)
            {
                var item = new ToggleMenuFlyoutItem { Text = column.Header, IsChecked = column.IsVisible };
                item.IsEnabled = !column.IsVisible || table.VisibleColumns.Count > 1;
                item.Click += (_, _) => column.IsVisible = item.IsChecked;
                menu.Items.Add(item);
            }
        }

        // one choice of a "Group by" menu: groups table by column when picked, checked while table is grouped by it
        private static RadioMenuFlyoutItem GroupItem(string text, TableColumn? column, TableModel table)
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = "GroupBy", IsChecked = table.GroupColumn == column };
            item.Click += (_, _) => table.GroupColumn = column;
            return item;
        }

        // calls update at once, whenever table is grouped by another column, and whenever that column is renamed
        private static void FollowGroupColumn(TableModel table, Action update)
        {
            TableColumn? followed = null;
            void Header_Changed(object? sender, PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(TableColumn.Header)) update();
            }
            void Follow()
            {
                if (followed != null) followed.PropertyChanged -= Header_Changed;
                followed = table.GroupColumn;
                if (followed != null) followed.PropertyChanged += Header_Changed;
                update();
            }
            table.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TableModel.GroupColumn)) Follow();
            };
            Follow();
        }

        // --- problem bar ---
        // moves the current cell to the next or the previous problem: from the current cell, or from the start without one
        private static void GoToProblem(TableModel table, DataTableGroups tables, bool backwards)
        {
            int row = tables.CurrentRow, column = tables.CurrentColumn;
            if (row < 0) (row, column) = backwards ? (0, 0) : (0, -1);
            (int Row, int Column)? problem = table.NextProblem(row, column, backwards);
            if (problem is { } place) tables.Select(place.Row, place.Column);
        }

        // --- visual tree ---
        // the first element called name in the visual tree under parent; null without one
        private static DependencyObject? FindNamed(DependencyObject parent, string name)
        {
            for (int index = 0; index < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                DependencyObject child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement { Name: var found } && found == name) return child;
                if (FindNamed(child, name) is DependencyObject inner) return inner;
            }
            return null;
        }
    }
}
