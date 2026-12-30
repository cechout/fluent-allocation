using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    public sealed partial class SeatSquare : UserControl
    {
        public static readonly DependencyProperty StateProperty =
            DependencyProperty.Register(nameof(State), typeof(SeatState), typeof(SeatSquare), new PropertyMetadata(SeatState.Free, (square, _) => ((SeatSquare)square).Update()));

        public SeatSquare()
        {
            InitializeComponent();
            Loaded += (_, _) => Update();
        }

        public SeatState State
        {
            get => (SeatState)GetValue(StateProperty);
            set => SetValue(StateProperty, value);
        }

        private void Update() => VisualStateManager.GoToState(this, State.ToString(), false);
    }
}
