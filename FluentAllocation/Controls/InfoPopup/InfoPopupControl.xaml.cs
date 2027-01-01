using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Windows.Foundation;


namespace FluentAllocation.Controls.InfoPopup
{
    // the info popup control:
    // an optional title, the info-button behind it and the info popup the info-button opens, which explains one value
    // or a group of them
    // - title: a text or any content; in the accent while the info popup is open
    // - info-button: opens and closes the info popup
    // - info popup: source intro, source links or the source line, description; placed by PlacementMode, inside the window
    //
    // only placement, title and info-button are configurable, never the info popup itself, so every info popup looks the same
    public sealed partial class InfoPopupControl : UserControl
    {
        // === constants ===

        // gap of the info popup to its anchor (the title for TitleAnchored, the info-button otherwise), in px
        private const double PopupHorizontalGap = 10; // towards the side the info popup opens to
        private const double PopupVerticalGap = 8; // above or below the anchor, per PlacementMode

        private const double PopupVerticalManualAdjustment = 18; // TitleAnchored only; lines the info popup up with the title TextBlock
        private const double TitleButtonGap = 4; // between the title and the info-button
        private const double PopupWindowEdgeMargin = 8; // minimum between the info popup and every window edge


        // === fields ===

        // InfoPopup sits at the window root, see RelocatePopupToWindowRoot
        // (guards the next click and the unload that hands it back)
        private bool _popupRelocated;

        private Panel _popupHost; // the panel InfoPopup hangs in, which its offsets count from; ButtonHost, then the window root
        private bool _needsPopupPlacement; // from open until placed, see UpdatePopupPlacement

        // backs SourceLinks, a plain read-only IList so XAML can fill it with nested elements
        // (like NavigationView.MenuItems)
        private readonly ObservableCollection<SourceLink> _sourceLinks = new();


        // === constructor ===

        public InfoPopupControl()
        {
            InitializeComponent();

            _popupHost = ButtonHost;
        }


        // === dependency properties ===

        // DependencyProperty: Title
        // the title as a text; collapsed with its layout space when empty
        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }
        public static readonly DependencyProperty TitleProperty =
            DependencyProperty.Register(
                nameof(Title),
                typeof(string),
                typeof(InfoPopupControl),
                new PropertyMetadata(string.Empty));

        // DependencyProperty: TitleContent
        // any content in the title slot, the alternative to Title;
        // for a title a string cannot express (several bound values, tabular figures)
        //
        // it follows the accent of the open info popup like Title, which a sibling TextBlock never could;
        // so it must not set its own Foreground (the color at rest is TitleForeground)
        public object TitleContent
        {
            get => GetValue(TitleContentProperty);
            set => SetValue(TitleContentProperty, value);
        }
        public static readonly DependencyProperty TitleContentProperty =
            DependencyProperty.Register(
                nameof(TitleContent),
                typeof(object),
                typeof(InfoPopupControl),
                new PropertyMetadata(null));

        // DependencyProperty: TitleTextWrapping
        // wrap or overflow
        public TextWrapping TitleTextWrapping
        {
            get => (TextWrapping)GetValue(TitleTextWrappingProperty);
            set => SetValue(TitleTextWrappingProperty, value);
        }
        public static readonly DependencyProperty TitleTextWrappingProperty =
            DependencyProperty.Register(
                nameof(TitleTextWrapping),
                typeof(TextWrapping),
                typeof(InfoPopupControl),
                new PropertyMetadata(TextWrapping.NoWrap));

        // DependencyProperty: TitleTextTrimming
        // how the title trims with NoWrap
        public TextTrimming TitleTextTrimming
        {
            get => (TextTrimming)GetValue(TitleTextTrimmingProperty);
            set => SetValue(TitleTextTrimmingProperty, value);
        }
        public static readonly DependencyProperty TitleTextTrimmingProperty =
            DependencyProperty.Register(
                nameof(TitleTextTrimming),
                typeof(TextTrimming),
                typeof(InfoPopupControl),
                new PropertyMetadata(TextTrimming.None));

        // DependencyProperty: TitleStyle
        // applied to the title TextBlock as is
        public Style TitleStyle
        {
            get => (Style)GetValue(TitleStyleProperty);
            set => SetValue(TitleStyleProperty, value);
        }
        public static readonly DependencyProperty TitleStyleProperty =
            DependencyProperty.Register(
                nameof(TitleStyle),
                typeof(Style),
                typeof(InfoPopupControl),
                new PropertyMetadata(null));

        // DependencyProperty: TitleForeground
        // only set when a consumer supplies one, so the ThemeResource default on TitleTextBlock stays theme-reactive
        // (Application.Current.Resources from code does not track a live theme change)
        public Brush TitleForeground
        {
            get => (Brush)GetValue(TitleForegroundProperty);
            set => SetValue(TitleForegroundProperty, value);
        }
        public static readonly DependencyProperty TitleForegroundProperty =
            DependencyProperty.Register(
                nameof(TitleForeground),
                typeof(Brush),
                typeof(InfoPopupControl),
                new PropertyMetadata(null, OnTitleForegroundChanged));

        private static void OnTitleForegroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not InfoPopupControl control || e.NewValue is not Brush brush) return;

            if (control.TitleTextBlock != null) control.TitleTextBlock.Foreground = brush;
            if (control.TitleContentPresenter != null) control.TitleContentPresenter.Foreground = brush;
        }

        // DependencyProperty: ShowInfoButton
        // shows the info-button, and with it the info popup
        public bool ShowInfoButton
        {
            get => (bool)GetValue(ShowInfoButtonProperty);
            set => SetValue(ShowInfoButtonProperty, value);
        }
        public static readonly DependencyProperty ShowInfoButtonProperty =
            DependencyProperty.Register(
                nameof(ShowInfoButton),
                typeof(bool),
                typeof(InfoPopupControl),
                new PropertyMetadata(true));

        // DependencyProperty: ButtonSize
        // width and height of the square info-button
        public double ButtonSize
        {
            get => (double)GetValue(ButtonSizeProperty);
            set => SetValue(ButtonSizeProperty, value);
        }
        public static readonly DependencyProperty ButtonSizeProperty =
            DependencyProperty.Register(
                nameof(ButtonSize),
                typeof(double),
                typeof(InfoPopupControl),
                new PropertyMetadata(22.0));

        public CornerRadius ButtonCornerRadius
        {
            get => (CornerRadius)GetValue(ButtonCornerRadiusProperty);
            set => SetValue(ButtonCornerRadiusProperty, value);
        }
        public static readonly DependencyProperty ButtonCornerRadiusProperty =
            DependencyProperty.Register(
                nameof(ButtonCornerRadius),
                typeof(CornerRadius),
                typeof(InfoPopupControl),
                new PropertyMetadata(new CornerRadius(4)));

        public Brush ButtonBackground
        {
            get => (Brush)GetValue(ButtonBackgroundProperty);
            set => SetValue(ButtonBackgroundProperty, value);
        }
        public static readonly DependencyProperty ButtonBackgroundProperty =
            DependencyProperty.Register(
                nameof(ButtonBackground),
                typeof(Brush),
                typeof(InfoPopupControl),
                new PropertyMetadata(new SolidColorBrush(Colors.Transparent)));

        // DependencyProperty: ButtonGlyph
        // the glyph of the info-button, from Segoe Fluent Icons
        // (see fluenticons.xyz)
        public string ButtonGlyph
        {
            get => (string)GetValue(ButtonGlyphProperty);
            set => SetValue(ButtonGlyphProperty, value);
        }
        public static readonly DependencyProperty ButtonGlyphProperty =
            DependencyProperty.Register(
                nameof(ButtonGlyph),
                typeof(string),
                typeof(InfoPopupControl),
                new PropertyMetadata("\uE946"));

        public double ButtonGlyphSize
        {
            get => (double)GetValue(ButtonGlyphSizeProperty);
            set => SetValue(ButtonGlyphSizeProperty, value);
        }
        public static readonly DependencyProperty ButtonGlyphSizeProperty =
            DependencyProperty.Register(
                nameof(ButtonGlyphSize),
                typeof(double),
                typeof(InfoPopupControl),
                new PropertyMetadata(12.0));

        // DependencyProperty: ButtonGlyphForeground
        // like TitleForeground; the default lives on ButtonGlyphIcon in XAML
        public Brush ButtonGlyphForeground
        {
            get => (Brush)GetValue(ButtonGlyphForegroundProperty);
            set => SetValue(ButtonGlyphForegroundProperty, value);
        }
        public static readonly DependencyProperty ButtonGlyphForegroundProperty =
            DependencyProperty.Register(
                nameof(ButtonGlyphForeground),
                typeof(Brush),
                typeof(InfoPopupControl),
                new PropertyMetadata(null, OnButtonGlyphForegroundChanged));

        private static void OnButtonGlyphForegroundChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is InfoPopupControl control && control.ButtonGlyphIcon != null && e.NewValue is Brush brush)
            {
                control.ButtonGlyphIcon.Foreground = brush;
            }
        }

        // DependencyProperty: Source
        // where the content comes from, as the source line above Description:
        // "Windows Management Instrumentation (WMI)" → "Source: Windows Management Instrumentation (WMI)"
        // (SourceLinks replaces it when filled)
        public string Source
        {
            get => (string)GetValue(SourceProperty);
            set => SetValue(SourceProperty, value);
        }
        public static readonly DependencyProperty SourceProperty =
            DependencyProperty.Register(
                nameof(Source),
                typeof(string),
                typeof(InfoPopupControl),
                new PropertyMetadata(string.Empty));

        // the source links, the clickable alternative to Source: one HyperlinkButton per link, filled in XAML:
        // <info:InfoPopupControl.SourceLinks>
        //     <info:SourceLink Label="..." Url="..." />
        // </info:InfoPopupControl.SourceLinks>
        public IList<SourceLink> SourceLinks => _sourceLinks;

        // DependencyProperty: SourceIntro
        // the source intro, a short text above the source links
        // (order in the info popup: SourceIntro, SourceLinks or Source, Description)
        public string SourceIntro
        {
            get => (string)GetValue(SourceIntroProperty);
            set => SetValue(SourceIntroProperty, value);
        }
        public static readonly DependencyProperty SourceIntroProperty =
            DependencyProperty.Register(
                nameof(SourceIntro),
                typeof(string),
                typeof(InfoPopupControl),
                new PropertyMetadata(string.Empty));

        // DependencyProperty: Description
        // the explanation, one TextBlock per paragraph;
        // a paragraph ends at \n, which is &#10; in XAML
        // (see SplitParagraphs)
        public string Description
        {
            get => (string)GetValue(DescriptionProperty);
            set => SetValue(DescriptionProperty, value);
        }
        public static readonly DependencyProperty DescriptionProperty =
            DependencyProperty.Register(
                nameof(Description),
                typeof(string),
                typeof(InfoPopupControl),
                new PropertyMetadata(string.Empty));

        // DependencyProperty: PlacementMode
        // anchor and direction of the info popup
        // (see PopupPlacementMode)
        public PopupPlacementMode PlacementMode
        {
            get => (PopupPlacementMode)GetValue(PlacementModeProperty);
            set => SetValue(PlacementModeProperty, value);
        }
        public static readonly DependencyProperty PlacementModeProperty =
            DependencyProperty.Register(
                nameof(PlacementMode),
                typeof(PopupPlacementMode),
                typeof(InfoPopupControl),
                new PropertyMetadata(PopupPlacementMode.Below));


        // === event handlers ===

        // the control left the tree:
        // it closes its relocated info popup and takes it back into ButtonHost, or the info popup would strand in the
        // window root
        private void InfoPopupControl_Unloaded(object sender, RoutedEventArgs e)
        {
            if (!_popupRelocated) return;

            InfoPopup.IsOpen = false;

            _popupHost.Children.Remove(InfoPopup);
            ButtonHost.Children.Add(InfoPopup);

            _popupHost = ButtonHost;
            _popupRelocated = false;
        }

        // info-button:
        // a click opens the info popup, placed first, or closes the open one
        //
        // PopupContentBorder is x:Load="False": FindName builds it on the first click, before the relocation, which
        // would move it out of reach of FindName
        private void InfoButton_Click(object sender, RoutedEventArgs e)
        {
            FindName(nameof(PopupContentBorder));

            RelocatePopupToWindowRoot();

            bool isOpening = !InfoPopup.IsOpen;

            // placed before opening, so it never shows at its last spot and jumps; every open places it again
            if (isOpening)
            {
                _needsPopupPlacement = true;
                UpdatePopupPlacement();
            }

            InfoPopup.IsOpen = isOpening;
        }

        // --- info popup ---
        // an open info popup turns its title and the glyph of its info-button to the accent color;
        // from Opened and Closed, since a light dismiss skips the click handler

        private void InfoPopup_Opened(object sender, object e)
        {
            VisualStateManager.GoToState(this, "PopupOpen", false);
        }

        private void InfoPopup_Closed(object sender, object e)
        {
            VisualStateManager.GoToState(this, "PopupClosed", false);
        }

        // title:
        // a new width of the title moves the info-button, which stands TitleButtonGap behind it
        //
        // title and info-button share a cell: the title reserves the room of the info-button with a right Margin,
        // the info-button sits at the title ActualWidth
        // (both title slots report here, the empty one measures zero)
        private void TitleSlot_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            double titleWidth = Math.Max(TitleTextBlock.ActualWidth, TitleContentPresenter.ActualWidth);

            ButtonHost.Margin = new Thickness(titleWidth + TitleButtonGap, 0, 0, 0);
        }

        // content of the info popup:
        // a new size finishes the first placement, once the content has a real size
        // (it reads 0x0 at the first click)
        private void PopupContent_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdatePopupPlacement();
        }


        public FrameworkElement InteractiveRegion => ButtonHost; // the only interactive part: the info-button with its info popup


        // === private helpers ===

        // hands InfoPopup over to the window root;
        // a root that takes no children leaves it where authored, and it rides along with the control
        //
        // a Popup counts its offsets from its panel, so inside ButtonHost it slides with every layout pass,
        // while at the root a placement holds
        private void RelocatePopupToWindowRoot()
        {
            if (_popupRelocated || XamlRoot?.Content is not Panel rootPanel) return;

            ButtonHost.Children.Remove(InfoPopup);
            rootPanel.Children.Add(InfoPopup);

            _popupHost = rootPanel;
            _popupRelocated = true;
        }

        // places the info popup once per open, in window coordinates;
        // only the last step turns them into offsets against its panel
        // (nothing at the window root)
        private void UpdatePopupPlacement()
        {
            if (!_needsPopupPlacement || _popupHost == null) return;
            if (PopupContentBorder == null || XamlRoot?.Content == null) return;

            // a popup cannot leave the window, so a long one is capped to it and scrolls inside
            PopupContentBorder.MaxHeight = Math.Max(XamlRoot.Size.Height - 2 * PopupWindowEdgeMargin, 0);

            // a real size only exists after the first open;
            // before that a Measure sees the text unbound and empty and comes out too small, so the first open stays
            // flagged and SizeChanged corrects it
            bool hasRealSize = PopupContentBorder.ActualWidth > 0 && PopupContentBorder.ActualHeight > 0;
            Size contentSize;

            if (hasRealSize)
            {
                contentSize = new Size(PopupContentBorder.ActualWidth, PopupContentBorder.ActualHeight);
            }
            else
            {
                PopupContentBorder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                contentSize = PopupContentBorder.DesiredSize;
            }

            if (contentSize.Width <= 0 || contentSize.Height <= 0) return;

            Point target = PlacementMode == PopupPlacementMode.TitleAnchored
                ? GetTitleAnchoredPosition(contentSize)
                : GetButtonAnchoredPosition(contentSize);

            target = ClampToWindow(target, contentSize);

            Point hostOrigin = _popupHost.TransformToVisual(XamlRoot.Content).TransformPoint(new Point(0, 0));

            InfoPopup.HorizontalOffset = target.X - hostOrigin.X;
            InfoPopup.VerticalOffset = target.Y - hostOrigin.Y;

            _needsPopupPlacement = !hasRealSize;
        }

        // pulls a placement back inside the window with PopupWindowEdgeMargin; every mode goes through here
        // (a Popup cannot render outside its XamlRoot, an overhang is cut off)
        private Point ClampToWindow(Point target, Size content)
        {
            double maxX = XamlRoot.Size.Width - content.Width - PopupWindowEdgeMargin;
            double maxY = XamlRoot.Size.Height - content.Height - PopupWindowEdgeMargin;

            // Min, then Max: an oversized popup keeps its top left corner visible
            return new Point(
                Math.Max(Math.Min(target.X, maxX), PopupWindowEdgeMargin),
                Math.Max(Math.Min(target.Y, maxY), PopupWindowEdgeMargin));
        }

        // left of the title text (TitleHost), the top a little above it; the edges are left to ClampToWindow
        private Point GetTitleAnchoredPosition(Size content)
        {
            Point origin = TitleHost.TransformToVisual(XamlRoot.Content).TransformPoint(new Point(0, 0));

            return new Point(
                origin.X - (content.Width + PopupHorizontalGap),
                origin.Y + PopupVerticalGap - PopupVerticalManualAdjustment);
        }

        // the four modes anchored on the info-button, never flipped; ClampToWindow keeps them inside
        // - Above and Below: centered over or under the info-button
        // - Left and Right: centered beside it
        private Point GetButtonAnchoredPosition(Size content)
        {
            Point origin = ButtonHost.TransformToVisual(XamlRoot.Content).TransformPoint(new Point(0, 0));

            return PlacementMode switch
            {
                PopupPlacementMode.Above => new Point(
                    origin.X + (ButtonSize - content.Width) / 2,
                    origin.Y - (content.Height + PopupVerticalGap)),

                PopupPlacementMode.Left => new Point(
                    origin.X - (content.Width + PopupHorizontalGap),
                    origin.Y + (ButtonSize - content.Height) / 2),

                PopupPlacementMode.Right => new Point(
                    origin.X + ButtonSize + PopupHorizontalGap,
                    origin.Y + (ButtonSize - content.Height) / 2),

                // Below, the default
                _ => new Point(
                    origin.X + (ButtonSize - content.Width) / 2,
                    origin.Y + ButtonSize + PopupVerticalGap),
            };
        }

        private Visibility BoolToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

        private Visibility GetTitleVisibility(string title, object titleContent) =>
            string.IsNullOrEmpty(title) && titleContent == null ? Visibility.Collapsed : Visibility.Visible;

        // room for a shown info-button right of the title; a Margin, so trimming and wrapping respect it
        private Thickness GetTitleMargin(double buttonSize, bool showInfoButton) =>
            showInfoButton ? new Thickness(0, 0, buttonSize + TitleButtonGap, 0) : new Thickness(0);

        // Source shows only without SourceLinks
        private Visibility GetSourceVisibility(string source, IList<SourceLink> sourceLinks) =>
            !string.IsNullOrEmpty(source) && sourceLinks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        private Visibility GetSourceLinksVisibility(IList<SourceLink> sourceLinks) =>
            sourceLinks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        private Visibility GetSourceIntroVisibility(string sourceIntro) =>
            string.IsNullOrEmpty(sourceIntro) ? Visibility.Collapsed : Visibility.Visible;

        private string FormatSource(string source) => $"Source: {source}";

        // the screen reader name of the info-button, with the title, so a page full of info-buttons does not read the same
        // name over and over:
        // "Seed"   → "More Information about Seed"
        // no title → "More Information"
        private string GetInfoButtonName(string title) =>
            string.IsNullOrEmpty(title) ? "More Information" : $"More Information about {title}";

        // the paragraphs of a text: its lines, trimmed, without the empty ones:
        // "a\n\n b" → "a", "b"
        private List<string> SplitParagraphs(string description)
        {
            if (string.IsNullOrEmpty(description)) return new List<string>();

            return description
                .Split('\n')
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToList();
        }
    }
}
