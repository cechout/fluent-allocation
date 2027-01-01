using System;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Controls
{
    // the resize grip:
    // the strip at the right edge of a column title that drags the column wider or narrower
    //
    // a subclass, because only an element itself can set the cursor it shows
    public sealed partial class ColumnResizeGrip : Grid
    {
        private double _startX; // the pointer at the press
        private double _startWidth; // the width of the column at the press
        private bool _dragging;

        public ColumnResizeGrip()
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent); // hit testable, draws nothing
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
            PointerPressed += OnPointerPressed;
            PointerMoved += OnPointerMoved;
            PointerReleased += OnPointerReleased;
            PointerCaptureLost += (_, _) => End();
        }

        public Func<double>? CurrentWidth { get; set; } // the width the drag starts from
        public Action<double>? Resize { get; set; } // takes the width the drag asks for
        public Action? Ended { get; set; } // the drag is over, by a release or a lost capture

        // a press: the drag starts from the width the column has
        private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (CurrentWidth == null) return;
            _startX = e.GetCurrentPoint(null).Position.X;
            _startWidth = CurrentWidth();
            _dragging = CapturePointer(e.Pointer);
            e.Handled = true;
        }

        // a move in a drag: asks for the width at the press plus the way the pointer went since
        private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_dragging) return;
            Resize?.Invoke(_startWidth + e.GetCurrentPoint(null).Position.X - _startX);
            e.Handled = true;
        }

        private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!_dragging) return;
            End();
            ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        }

        private void End()
        {
            if (!_dragging) return;
            _dragging = false;
            Ended?.Invoke();
        }
    }
}
