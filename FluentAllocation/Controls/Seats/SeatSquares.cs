using System.Collections.Generic;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // the seats of one option side by side, a seat square each
    public sealed class SeatSquares : StackPanel
    {
        private const double SeatGap = 3; // first cut; between two seat squares

        public static readonly DependencyProperty SeatsProperty =
            DependencyProperty.Register(nameof(Seats), typeof(IReadOnlyList<SeatState>), typeof(SeatSquares), new PropertyMetadata(null, (panel, _) => ((SeatSquares)panel).Update()));

        public SeatSquares()
        {
            Orientation = Orientation.Horizontal;
            Spacing = SeatGap;
        }

        public IReadOnlyList<SeatState>? Seats
        {
            get => (IReadOnlyList<SeatState>?)GetValue(SeatsProperty);
            set => SetValue(SeatsProperty, value);
        }

        private void Update()
        {
            Children.Clear();
            if (Seats == null) return;
            foreach (SeatState seat in Seats) Children.Add(new SeatSquare { State = seat });
        }
    }
}
