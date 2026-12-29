using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Controls
{
    // moves the commands of a bar into its "more" menu from the end on, as far as the room asks:
    // the dynamic overflow of the platform stays off, every command is measured in the bar each time it is laid out
    // there (a label or a chevron that changes its width counts at once), a hidden command takes no room, and the
    // split follows the room the bar has
    public sealed class CommandBarOverflow
    {
        // === fields ===

        private const double MoreButtonFallback = 48; // the "more" button before it was seen
        private const double FallbackWidth = 40; // a command not measured yet

        private readonly CommandBar _bar;
        private readonly Func<double> _room;
        private readonly List<ICommandBarElement> _order;
        private readonly Dictionary<ICommandBarElement, double> _widths = [];
        private double _overhead; // what the bar takes beside its commands and the "more" button
        private double _moreWidth = MoreButtonFallback;
        private int _split = -1; // the first unit in the menu; -1 before the first split
        private bool _queued;


        // === constructor ===

        // the commands in the order they leave the bar from the end; room says how wide the bar may be
        public CommandBarOverflow(CommandBar bar, Func<double> room)
        {
            _bar = bar;
            _room = room;
            _order = [.. bar.PrimaryCommands];
            bar.Loaded += (_, _) => Queue();

            // a command that grows or shrinks in the bar, or is shown or hidden, splits again
            foreach (ICommandBarElement element in _order)
            {
                if (element is not FrameworkElement framework) continue;
                framework.SizeChanged += (_, _) =>
                {
                    if (!element.IsInOverflow) Queue();
                };
                framework.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => Queue());
            }
            bar.SizeChanged += (_, _) => Queue();
        }


        // a command is about to go into the bar (false) or into the menu (true); a button with a menu changes its
        // shape there before it is added
        public event Action<ICommandBarElement, bool>? Placing;


        // === split ===

        // splits the commands between the bar and the menu by the room the bar has now; called when that room changed
        public void Update()
        {
            Measure();
            if (_order.Any(element => Visible(element) && !_widths.ContainsKey(element))) return;

            double room = _room();
            if (room <= 0) return;

            List<List<ICommandBarElement>> units = Units();
            double all = units.Sum(Width);
            double budget = all + _overhead > room ? room - _overhead - _moreWidth : room - _overhead;

            int split = units.Count;
            double used = 0;
            for (int index = 0; index < units.Count; index++)
            {
                used += Width(units[index]);
                if (used > budget)
                {
                    split = index;
                    break;
                }
            }

            // an unchanged split rebuilds nothing, or every resize tick would flicker the labels
            if (split == _split) return;
            _split = split;

            _bar.PrimaryCommands.Clear();
            _bar.SecondaryCommands.Clear();
            for (int index = 0; index < units.Count; index++)
            {
                IList<ICommandBarElement> target = index < split ? _bar.PrimaryCommands : _bar.SecondaryCommands;
                foreach (ICommandBarElement element in units[index])
                {
                    // a separator does not open the menu
                    if (element is AppBarSeparator && target == _bar.SecondaryCommands && target.Count == 0) continue;
                    Placing?.Invoke(element, target == _bar.SecondaryCommands);
                    target.Add(element);
                }
            }
        }

        // once per layout pass, after the bar has its new widths
        private void Queue()
        {
            if (_queued) return;
            _queued = true;
            _bar.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                _queued = false;
                Update();
            });
        }

        // the widths of the commands laid out in the bar now, of the "more" button, and of the rest of the bar
        private void Measure()
        {
            double commands = 0;
            foreach (ICommandBarElement element in _bar.PrimaryCommands)
            {
                if (element is not FrameworkElement framework || !Visible(element)) continue;
                if (framework.ActualWidth > 0) _widths[element] = framework.ActualWidth;
                commands += _widths.GetValueOrDefault(element, FallbackWidth);
            }

            bool menuShown = _bar.SecondaryCommands.Count > 0;
            if (FindNamed(_bar, "MoreButton") is FrameworkElement more && more.Visibility == Visibility.Visible && more.ActualWidth > 0) _moreWidth = more.ActualWidth;
            if (_bar.ActualWidth > 0) _overhead = Math.Max(0, _bar.ActualWidth - commands - (menuShown ? _moreWidth : 0));
        }

        private static bool Visible(ICommandBarElement element) => element is not UIElement ui || ui.Visibility == Visibility.Visible;

        private static DependencyObject? FindNamed(DependencyObject root, string name)
        {
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, index);
                if (child is FrameworkElement { Name: var found } && found == name) return child;
                if (FindNamed(child, name) is DependencyObject deeper) return deeper;
            }
            return null;
        }

        // a separator goes with the command after it, so it never stands alone at the end of the bar
        private List<List<ICommandBarElement>> Units()
        {
            List<List<ICommandBarElement>> units = [];
            List<ICommandBarElement> pending = [];
            foreach (ICommandBarElement element in _order)
            {
                pending.Add(element);
                if (element is AppBarSeparator) continue;
                units.Add(pending);
                pending = [];
            }
            if (pending.Count > 0) units.Add(pending);
            return units;
        }

        // a hidden command takes no room
        private double Width(List<ICommandBarElement> unit) => unit.Where(Visible).Sum(element => _widths.GetValueOrDefault(element, FallbackWidth));
    }
}
