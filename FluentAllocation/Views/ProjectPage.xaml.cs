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
    // a project in its tab, on the session of that tab
    public sealed partial class ProjectPage : Page
    {
        // === fields ===

        // the run below the separator, which stays in place while the settings scroll; a first cut
        private const double CrowdedNameMaxWidth = 320; // a long option name ends in the ellipsis; first cut
        private const double RunAreaHeight = 72; // 16 + a 40 high button + 16, the page padding

        private const double SearchGap = 8; // between a command bar and its search box

        // the reasons beside the result table, starting at their least width; first cut
        private const double ReasonsMinWidth = 200;
        private const double ReasonsMaxShare = 0.5; // of the result step

        private const int CopiedCheckTime = 1500; // ms the copy button shows its check; first cut
        private const double FactInset = 7.4; // the hint before a first run, on the title of the choice bar

        // the value tiles over the result, as the mockup draws them; a first cut
        private const double TileGap = 8;
        private static readonly Thickness TilePadding = new(12, 10, 12, 12);
        private const double TileValueGap = 2; // from the name down to the value
        private const double UnitBaselineShift = 2; // lifts the smaller unit onto the baseline of the value
        private const double TileMinWidth = 150; // narrower, the tiles of a row break into two rows; first cut

        // a step chosen in the selector bar slides in from its side, as a frame slides in a page; a first cut, not
        // measured against the frame yet
        private const float StepSlide = 120; // how far out it starts
        private static readonly TimeSpan StepSlideDuration = TimeSpan.FromMilliseconds(300);

        private int _shownStep = -1;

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

            // a number box of the lottery lets go of the focus on Enter or Esc, and a press beside the controls takes it
            // away, so the caret is never stuck in it (the box handles Enter itself, so these see handled events too)
            OptionsPerParticipantBox.AddHandler(KeyDownEvent, new KeyEventHandler(LotteryNumber_KeyDown), true);
            FixedSeedBox.AddHandler(KeyDownEvent, new KeyEventHandler(LotteryNumber_KeyDown), true);
            LotteryScroller.AddHandler(PointerPressedEvent, new PointerEventHandler(LotteryScroller_PointerPressed), true);
            LotteryScroller.LostFocus += (_, _) => LotteryScroller.IsTabStop = false;

            // the room of a bar is its column, the tools row without the search box and the gap before it
            _participantOverflow = new CommandBarOverflow(ParticipantCommands, () => ParticipantToolsGrid.ActualWidth - ParticipantSearch.ActualWidth - SearchGap);
            _optionOverflow = new CommandBarOverflow(OptionCommands, () => OptionToolsGrid.ActualWidth - OptionSearch.ActualWidth - SearchGap);
            _resultOverflow = new CommandBarOverflow(ResultCommands, () => ResultToolsGrid.ActualWidth - ResultParticipantSearch.ActualWidth - SearchGap);

            // the reasons grow to the left, so the grip drags a negative width
            // kept across restarts once dragged
            ReasonsPane.Width = SettingsService.Instance.ReasonsWidth is double kept && kept >= ReasonsMinWidth ? kept : ReasonsMinWidth;
            ReasonsGrip.CurrentWidth = () => -ReasonsPane.Width;
            ReasonsGrip.Resize = width => ReasonsPane.Width = ClampReasons(-width);
            ReasonsGrip.Ended = () => SettingsService.Instance.ReasonsWidth = ReasonsPane.Width;

            foreach (CommandBarOverflow overflow in new[] { _participantOverflow, _optionOverflow, _resultOverflow }) overflow.Placing += PlaceMenuButton;
            MenuButton(ParticipantColumnsButton, menu => FillColumns(menu, ViewModel.ParticipantTable.Table));
            MenuButton(GroupButton, FillGroup);
            MenuButton(OptionColumnsButton, menu => FillColumns(menu, ViewModel.OptionTable.Table));
            ViewModel.AskKeepByHand = AskKeepByHandAsync;
            MenuButton(ResultGroupButton, FillResultGroup);
            MenuButton(ExportButton, FillExport);

            // each table under the header over its groups, which sorts, filters and sizes the columns of them all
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
            // the group buttons name the grouping column as it is now: set once here, since a restored view groups before
            // the page exists, and again when the grouping changes or its column is renamed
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
            ShowStep(ViewModel.SelectedTabIndex);
        }


        // === function bindings ===

        // the crowded options on the insets of the status row of the bar above them (7.4, a graph title), a section gap
        // under its legend; first cut
        private Thickness GetCrowdedMargin() => new(7.4, 16, 7.4, 0);
        private double GetCrowdedColumnGap() => 24;

        public InfoBarSeverity ExportSeverity(bool failed) => failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;

        public InfoBarSeverity ProblemSeverity(bool hasErrors) => hasErrors ? InfoBarSeverity.Error : InfoBarSeverity.Warning;

        public string RenameName(string name) => $"Rename {name}";

        public Thickness GetFactInset(double top) => new(FactInset, top, 0, 0);

        public Visibility ResultTableVisibility(bool hasResult, bool isView) => hasResult && isView ? Visibility.Visible : Visibility.Collapsed;

        public bool Both(bool first, bool second) => first && second;

        public Visibility ReasonsVisibility(bool hasResult, bool shows) => hasResult && shows ? Visibility.Visible : Visibility.Collapsed;

        public string ResultStatus(bool participants, string participantStatus, string optionStatus) => participants ? participantStatus : optionStatus;

        public string ResultChecked(bool participants, string participantChecked, string optionChecked) => participants ? participantChecked : optionChecked;


        // === renaming ===

        // the title becomes a text box over it; Enter renames, Esc keeps the name, and leaving it renames too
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

        private void TitleEditor_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter) EndRename(true);
            else if (e.Key == Windows.System.VirtualKey.Escape) EndRename(false);
            else return;
            e.Handled = true;
        }

        private void TitleEditor_LostFocus(object sender, RoutedEventArgs e)
        {
            if (TitleEditor.Visibility == Visibility.Visible && !RenameProblem.IsOpen) EndRename(true);
        }

        // a name the file cannot take keeps the box open with the reason under it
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


        // === undo ===

        private void Undo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Run(ViewModel.UndoCommand, args);

        private void Redo_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) => Run(ViewModel.RedoCommand, args);

        // not while a text box has the focus, which undoes its own typing
        private void Run(System.Windows.Input.ICommand command, KeyboardAcceleratorInvokedEventArgs args)
        {
            if (FocusManager.GetFocusedElement(XamlRoot) is TextBox) return;
            args.Handled = true;
            if (command.CanExecute(null)) command.Execute(null);
        }


        // === steps ===

        private void Steps_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
        {
            int index = sender.Items.IndexOf(sender.SelectedItem);
            if (index >= 0) ViewModel.SelectedTabIndex = index;
        }

        // the view model changed its step (a run that succeeds moves on to the result, a load back to the
        // participants): the selector bar and the panels follow
        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ProjectViewModel.SelectedTabIndex)) ShowStep(ViewModel.SelectedTabIndex);
        }

        private void ShowStep(int index)
        {
            index = Math.Clamp(index, 0, Steps.Items.Count - 1);
            if (Steps.SelectedItem != Steps.Items[index]) Steps.SelectedItem = Steps.Items[index];
            UIElement[] panels = [ParticipantsPanel, OptionsPanel, LotteryPanel, ResultPanel];
            for (int step = 0; step < panels.Length; step++) panels[step].Visibility = step == index ? Visibility.Visible : Visibility.Collapsed;

            // the step the page opens on shows at once; a change slides in from the right going on, from the left back
            if (_shownStep >= 0 && _shownStep != index) SlideIn(panels[index], index > _shownStep ? 1 : -1);
            _shownStep = index;
        }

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


        // === table tools ===

        // the room of a command bar changed: its commands move between the bar and its "more" menu
        private void ParticipantTools_SizeChanged(object sender, SizeChangedEventArgs e) => _participantOverflow.Update();

        private void OptionTools_SizeChanged(object sender, SizeChangedEventArgs e) => _optionOverflow.Update();

        private void ResultTools_SizeChanged(object sender, SizeChangedEventArgs e) => _resultOverflow.Update();

        // the seed of the run to the clipboard; the button shows a check for a moment, as a copy button does
        private async void CopySeed_Click(object sender, RoutedEventArgs e)
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(ViewModel.Result.SeedText);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
            CopySeedIcon.Glyph = "\uE73E"; // check
            await System.Threading.Tasks.Task.Delay(CopiedCheckTime);
            CopySeedIcon.Glyph = "\uE8C8"; // copy
        }

        private void SelectProblems_Click(object sender, RoutedEventArgs e) => ViewModel.Result.SelectProblems();

        // a new run while options are set by hand: keep them for the draw, draw them again, or run nothing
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

        // a narrower window takes the reasons down with it, never past half the step
        private void ResultPanel_SizeChanged(object sender, SizeChangedEventArgs e) => ReasonsPane.Width = ClampReasons(ReasonsPane.Width);

        private double ClampReasons(double width) => Math.Round(Math.Clamp(width, ReasonsMinWidth, Math.Max(ReasonsMinWidth, ResultPanel.ActualWidth * ReasonsMaxShare)));


        // === participants ===

        // a new participant at the end, with its name open to type
        private void AddParticipant_Click(object sender, RoutedEventArgs e)
        {
            TableRow row = ViewModel.ParticipantTable.Table.AddRow();
            ParticipantTables.EditCell(row, 1);
        }

        private void DeleteParticipants_Click(object sender, RoutedEventArgs e) => ViewModel.ParticipantTable.Table.RemoveChecked();

        private void DuplicateParticipants_Click(object sender, RoutedEventArgs e) => ViewModel.ParticipantTable.Table.DuplicateChecked();

        // a new attribute column, its title open for a name
        private void AddAttribute_Click(object sender, RoutedEventArgs e)
        {
            string name = ViewModel.AddAttribute();
            if (ViewModel.ParticipantTable.Table.Columns.FirstOrDefault(column => column.Header == name) is TableColumn column) ParticipantTables.BeginRename(column);
        }

        private void PreviousParticipantProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.ParticipantTable.Table, ParticipantTables, backwards: true);

        private void NextParticipantProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.ParticipantTable.Table, ParticipantTables, backwards: false);

        private void AddPriority_Click(object sender, RoutedEventArgs e) => ViewModel.AddPriority();


        // the group menu: none, or one of the attributes
        private void FillGroup(MenuFlyout menu)
        {
            TableModel table = ViewModel.ParticipantTable.Table;
            menu.Items.Add(GroupItem("None", null, table));
            foreach (TableColumn column in ViewModel.ParticipantTable.GroupColumns) menu.Items.Add(GroupItem(column.Header, column, table));
        }

        private static RadioMenuFlyoutItem GroupItem(string text, TableColumn? column, TableModel table)
        {
            var item = new RadioMenuFlyoutItem { Text = text, GroupName = "GroupBy", IsChecked = table.GroupColumn == column };
            item.Click += (_, _) => table.GroupColumn = column;
            return item;
        }

        // one row per crowded option, the names in one column so the details start on one line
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

        private void UpdateGroupLabel()
        {
            GroupButton.Label = $"Group by: {ViewModel.ParticipantTable.Table.GroupColumn?.Header ?? "None"}";
        }


        // === options ===

        private void AddOption_Click(object sender, RoutedEventArgs e)
        {
            TableRow row = ViewModel.OptionTable.Table.AddRow();
            OptionTables.EditCell(row, 1);
        }

        private void DeleteOptions_Click(object sender, RoutedEventArgs e) => ViewModel.OptionTable.Table.RemoveChecked();

        private void DuplicateOptions_Click(object sender, RoutedEventArgs e) => ViewModel.OptionTable.Table.DuplicateChecked();

        private void PreviousOptionProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.OptionTable.Table, OptionTables, backwards: true);

        private void NextOptionProblem_Click(object sender, RoutedEventArgs e) => GoToProblem(ViewModel.OptionTable.Table, OptionTables, backwards: false);


        // === result ===

        // the participants or the options, one segment for each; the segments as high as the bar buttons beside them
        private void ResultViewSegmented_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ResultViewSegmented.SelectedIndex >= 0) ViewModel.Result.View = ResultViewSegmented.SelectedIndex == 1 ? ResultView.Options : ResultView.Participants;
        }

        private void ShowResultView()
        {
            ResultViewSegmented.SelectedIndex = ViewModel.Result.View == ResultView.Options ? 1 : 0;
            // the box a bar toggle shows is its inner border, 6 in from the top and the bottom of the button
            if (FindNamed(DetailsToggle, "AppBarToggleButtonInnerBorder") is not FrameworkElement { ActualHeight: > 0 } box) return;
            ResultViewSegmented.Height = box.ActualHeight;
            FillSegments(ResultViewSegmented, box.ActualHeight);
        }

        // --- workaround: segments that do not fill their control ---
        // the toolkit Segmented sizes each segment to its content and draws its hover 3 in from the segment
        // (CommunityToolkit.WinUI.Controls.Segmented 8.3, SegmentedItem.xaml, PART_Hover and its margin converter),
        // so in a control taller than the content the selection and the hover leave a strip of the track free; each
        // segment takes the whole inner height and its hover the whole segment
        private static void FillSegments(CommunityToolkit.WinUI.Controls.Segmented segmented, double height)
        {
            foreach (CommunityToolkit.WinUI.Controls.SegmentedItem item in segmented.Items.OfType<CommunityToolkit.WinUI.Controls.SegmentedItem>())
            {
                item.Height = height; // the segments lie over the frame of the track, not inside it
                if (FindNamed(item, "PART_Hover") is FrameworkElement hover) hover.Margin = new Thickness(0);
                else item.Loaded += (_, _) => { if (FindNamed(item, "PART_Hover") is FrameworkElement late) late.Margin = new Thickness(0); };
            }
        }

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

        // the group menu of the result: none, or one of the attributes
        private void FillResultGroup(MenuFlyout menu)
        {
            TableModel table = ViewModel.Result.ParticipantTable;
            menu.Items.Add(GroupItem("None", null, table));
            foreach (TableColumn column in ViewModel.Result.GroupColumns) menu.Items.Add(GroupItem(column.Header, column, table));
        }

        private void UpdateResultGroupLabel()
        {
            ResultGroupButton.Label = $"Group by: {ViewModel.Result.ParticipantTable.GroupColumn?.Header ?? "None"}";
        }

        // the export menu: a workbook, or csv files
        private void FillExport(MenuFlyout menu)
        {
            menu.Items.Add(new MenuFlyoutItem { Text = "Workbook", Command = ViewModel.ExportWorkbookCommand, Icon = new FontIcon { Glyph = "\uE9F9" } });
            menu.Items.Add(new MenuFlyoutItem { Text = "CSV files", Command = ViewModel.ExportCsvCommand, Icon = new FontIcon { Glyph = "\uE8A5" } });
        }

        // the value tiles: the name secondary in caption, the value in body large with its unit secondary
        // one card per tile, all as wide as each other and as tall as the tallest
        private void ShowTiles() => ShowTiles(ResultTiles, ViewModel.Result.Tiles);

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

        private void Tiles_SizeChanged(object sender, SizeChangedEventArgs e) => PlaceTiles((Grid)sender);

        // the tiles side by side in equal shares while each keeps its least width, else in as few even rows as it
        // takes (four as two by two)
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


        // === lottery focus ===

        private void LotteryNumber_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Escape) ReleaseLotteryFocus(FocusState.Keyboard);
        }

        // the link beside the Allocation section title was clicked: opens the "How the Allocation Works" page as a tab
        // of the window this step is in
        private void Explain_Click(object sender, RoutedEventArgs e)
        {
            for (DependencyObject? element = this; element != null; element = VisualTreeHelper.GetParent(element))
            {
                if (element is not ProjectsPage tabs) continue;
                tabs.ShowExplain();
                return;
            }
        }

        // a press that hits no control of its own (a card counts as none) takes the focus off the box it was in
        private void LotteryScroller_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            for (DependencyObject? element = e.OriginalSource as DependencyObject; element != null && element != LotteryScroller; element = VisualTreeHelper.GetParent(element))
            {
                if (element is TextBox or ComboBox or ToggleSwitch or Slider or NumberBox or ScrollBar || element is ButtonBase and not CommunityToolkit.WinUI.Controls.SettingsCard) return;
            }
            ReleaseLotteryFocus(FocusState.Pointer);
        }

        // the scroller takes the focus for a moment, a stop only while it holds it, and drops it again when it leaves
        private void ReleaseLotteryFocus(FocusState state)
        {
            LotteryScroller.IsTabStop = true;
            LotteryScroller.Focus(state);
        }


        // === both tables ===

        // Ctrl+V outside the tables and text boxes adds the copied rows at the end of the table of the step, so an
        // empty table can be filled; inside a table the table pastes from its current cell
        private async void Paste_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
        {
            TableModel? table = ViewModel.SelectedTabIndex switch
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

        private static bool IsInTable(DependencyObject element)
        {
            for (DependencyObject? current = element; current != null; current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            {
                if (current is DataTable) return true;
            }
            return false;
        }

        // the column menu: a check per column to show or hide it; the last one shown cannot be hidden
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

        // a bar button that opens a menu, filled fresh each time it opens; in the "more" menu of its bar it opens
        // as a sub menu on hover, as a menu item with a sub menu does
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

        // a menu button hands its menu over as its Flyout before it goes into the "more" menu, where the platform
        // opens a Flyout as a sub menu on hover; it only does so for a button that has one when it is added
        // (the CommandBar template collapses AppBarButtonHasFlyoutChevronVisibility; set back, the button finds it first)
        private void PlaceMenuButton(ICommandBarElement element, bool inMenu)
        {
            if (element is not AppBarButton button || !_menus.TryGetValue(button, out MenuFlyout? menu)) return;
            button.Flyout = inMenu ? menu : null;
            if (inMenu) button.Resources["AppBarButtonHasFlyoutChevronVisibility"] = Visibility.Visible;
            else button.Resources.Remove("AppBarButtonHasFlyoutChevronVisibility");
        }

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

        // moves to the next or previous problem: from the current cell, or from the start without one
        private static void GoToProblem(TableModel table, DataTableGroups tables, bool backwards)
        {
            int row = tables.CurrentRow, column = tables.CurrentColumn;
            if (row < 0) (row, column) = backwards ? (0, 0) : (0, -1);
            (int Row, int Column)? problem = table.NextProblem(row, column, backwards);
            if (problem is { } place) tables.Select(place.Row, place.Column);
        }
    }
}
