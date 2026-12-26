using System;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Controls
{
    // the strip at the right edge of a column header that drags the column wider or narrower; a subclass, because
    // only an element itself can set the cursor it shows
    public sealed partial class ColumnResizeGrip : Grid
    {
        private double _startX;
        private double _startWidth;
        private bool _dragging;

        public ColumnResizeGrip()
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent); // hit testable, draws nothing
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
            PointerPressed += OnPointerPressed;
            PointerMoved += OnPointerMoved;
            PointerReleased += OnPointerReleased;
            PointerCaptureLost += (_, _) => _dragging = false;
        }

        // the width the drag starts from, and where a new width goes
        public Func<double>? CurrentWidth { get; set; }

        public Action<double>? Resize { get; set; }

        private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (CurrentWidth == null) return;
            _startX = e.GetCurrentPoint(null).Position.X;
            _startWidth = CurrentWidth();
            _dragging = CapturePointer(e.Pointer);
            e.Handled = true;
        }

        private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (!_dragging) return;
            Resize?.Invoke(_startWidth + e.GetCurrentPoint(null).Position.X - _startX);
            e.Handled = true;
        }

        private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            ReleasePointerCapture(e.Pointer);
            e.Handled = true;
        }
    }
}
