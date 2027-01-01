using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Controls
{
    // the more menu of a bar:
    // moves the commands of a CommandBar into its more menu from the end on, as far as the room asks
    //
    // how:
    // - the dynamic overflow of the platform stays off
    // - every command is measured in the bar each time it is laid out there, so a label or a chevron that changes its
    //   width counts at once
    // - a hidden command takes no room
    // - the split follows the room the bar has
    //
    // Update is called when that room changed; Placing tells the host before a command changes its place
    public sealed class CommandBarOverflow
    {
        // === fields ===

        // --- widths before the first measure ---
        private const double MoreButtonFallback = 48; // the button that opens the more menu
        private const double FallbackWidth = 40; // a command

        private readonly CommandBar _bar;
        private readonly Func<double> _room; // how wide the bar may be
        private readonly List<ICommandBarElement> _order; // every command, in the order of the bar
        private readonly Dictionary<ICommandBarElement, double> _widths = []; // by command, its width as last laid out in the bar
        private double _overhead; // what the bar takes beside its commands and the button that opens the more menu
        private double _moreWidth = MoreButtonFallback; // the button that opens the more menu
        private int _split = -1; // the first unit in the more menu; -1 before the first split
        private bool _queued; // an Update waits for the end of the layout pass


        // === constructor ===

        // bar: the bar, whose commands leave it from the end
        // room: says how wide the bar may be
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


        // a command is about to go into the bar (false) or into the more menu (true);
        // a bar button with a menu changes its shape for that place before it is added
        public event Action<ICommandBarElement, bool>? Placing;


        // === split ===

        // splits the commands between the bar and the more menu by the room the bar has at the moment;
        // called when that room changed
        public void Update()
        {
            Measure();
            if (_order.Any(element => Visible(element) && !_widths.ContainsKey(element))) return;

            double room = _room();
            if (room <= 0) return;

            List<List<ICommandBarElement>> units = Units();
            double all = units.Sum(Width);
            // the button that opens the more menu takes room only where a command has to go into it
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
                    // a separator is not the first thing in the more menu
                    if (element is AppBarSeparator && target == _bar.SecondaryCommands && target.Count == 0) continue;
                    Placing?.Invoke(element, target == _bar.SecondaryCommands);
                    target.Add(element);
                }
            }
        }

        // queues one Update per layout pass, after the bar has its new widths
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

        // measures the commands laid out in the bar, the button that opens the more menu, and the rest of the bar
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

        // the first element called name in the visual tree under root; null without one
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

        // the commands in the units that move together:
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

        // the width of a unit; a hidden command takes no room
        private double Width(List<ICommandBarElement> unit) => unit.Where(Visible).Sum(element => _widths.GetValueOrDefault(element, FallbackWidth));
    }
}
