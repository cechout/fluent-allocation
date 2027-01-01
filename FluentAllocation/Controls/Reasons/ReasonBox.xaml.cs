using FluentAllocation.Engines;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the reason box:
    // one line of the details pane beside the result, as a colored box;
    // the whole line shows on hover and is its name for a screen reader
    public sealed partial class ReasonBox : UserControl
    {
        // DependencyProperty: Line
        // the line the reason box shows; a change shows it at once
        public static readonly DependencyProperty LineProperty =
            DependencyProperty.Register(nameof(Line), typeof(ReasonLine), typeof(ReasonBox), new PropertyMetadata(null, (box, _) => ((ReasonBox)box).Update()));

        public ReasonBox()
        {
            InitializeComponent();
            Loaded += (_, _) => Update();
            ActualThemeChanged += (_, _) => Update(); // the fill of a choice comes from code, per theme
        }

        public ReasonLine? Line
        {
            get => (ReasonLine?)GetValue(LineProperty);
            set => SetValue(LineProperty, value);
        }

        // shows Line: its number or glyph, its title, its fill, and its whole text on hover and as screen reader name
        private void Update()
        {
            if (Line is not ReasonLine line) return;
            NumberText.Text = line.Number;
            NumberText.Visibility = line.Number.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

            // without a number (or the glyph of one set by hand or drawn as a free seat) the title takes its place, or the
            // column gap would still push it in
            bool glyph = line.Kind is ReasonKind.ByHand or ReasonKind.FreeSeat;
            KindIcon.Glyph = line.Kind == ReasonKind.FreeSeat ? ViewModels.ResultViewModel.FreeSeatGlyph : ViewModels.ResultViewModel.PencilGlyph;
            bool lead = line.Number.Length > 0 || glyph;
            Grid.SetColumn(TitleText, lead ? 1 : 0);
            Grid.SetColumnSpan(TitleText, lead ? 1 : 2);
            TitleText.Text = line.Title;
            ToolTipService.SetToolTip(this, line.Text);
            AutomationProperties.SetName(this, line.Text);

            // a choice in the area fill of its part of the choice bar, so the colors read the same
            if (line.Kind == ReasonKind.Chosen) Box.Background = ChoiceBarParts.AreaBrush(line.Choice, ActualTheme == ElementTheme.Dark);
            else Box.ClearValue(Panel.BackgroundProperty);
            VisualStateManager.GoToState(this, line.Kind.ToString(), false);
        }
    }
}
