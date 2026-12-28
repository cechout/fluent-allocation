using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Controls
{
    // moves the commands of a bar into its "more" menu from the end on, as far as the room asks:
    // the dynamic overflow of the platform stays off, every command is measured once with its label in the bar,
    // and the split follows the room the bar has
    public sealed class CommandBarOverflow
    {
        // === fields ===

        private const double MoreButtonWidth = 48; // the "more" button, once something is in the menu
        private const double FallbackWidth = 40; // a command not measured yet

        private readonly CommandBar _bar;
        private readonly Func<double> _room;
        private readonly List<ICommandBarElement> _order;
        private readonly Dictionary<ICommandBarElement, double> _widths = [];
        private int _split = -1; // the first unit in the menu; -1 before the first split


        // === constructor ===

        // the commands in the order they leave the bar from the end; room says how wide the bar may be
        public CommandBarOverflow(CommandBar bar, Func<double> room)
        {
            _bar = bar;
            _room = room;
            _order = [.. bar.PrimaryCommands];
            bar.Loaded += (_, _) => bar.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Update);
        }


        // a command is about to go into the bar (false) or into the menu (true); a button with a menu changes its
        // shape there before it is added
        public event Action<ICommandBarElement, bool>? Placing;


        // === split ===

        // splits the commands between the bar and the menu by the room the bar has now; called when that room changed
        public void Update()
        {
            // a command is measured the first time it is laid out in the bar, which a bar shown later does later
            foreach (ICommandBarElement element in _bar.PrimaryCommands)
            {
                if (!_widths.ContainsKey(element) && element is FrameworkElement framework && framework.ActualWidth > 0) _widths[element] = framework.ActualWidth;
            }
            if (_order.Any(element => !_widths.ContainsKey(element))) return;

            double room = _room();
            if (room <= 0) return;

            List<List<ICommandBarElement>> units = Units();
            double all = units.Sum(Width);
            double budget = all > room ? room - MoreButtonWidth : room;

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

        private double Width(List<ICommandBarElement> unit) => unit.Sum(element => _widths.GetValueOrDefault(element, FallbackWidth));
    }
}
