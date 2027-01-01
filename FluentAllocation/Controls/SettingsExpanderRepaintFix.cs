using System;
using System.Collections.Generic;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FluentAllocation.Controls
{
    // --- workaround: SettingsExpander content goes blank after collapse/expand ---
    // problem: the inner ItemsRepeater stops rendering after a quick collapse and expand (or hide and show) and its
    // items stay invisible until a layout pass, such as a scroll or a resize:
    // https://github.com/microsoft/microsoft-ui-xaml/issues/9337
    // fix: force that pass right away, on the items repeater of the expander and on the repeaters its items hold
    // (the rows of a table)
    public static class SettingsExpanderRepaintFix
    {
        // attaches the fix to an expander, once; its handlers follow the expander in and out of the tree
        public static void Attach(SettingsExpander expander)
        {
            expander.Loaded += Expander_Loaded;
            expander.Unloaded += Expander_Unloaded;
            if (expander.IsLoaded) Expander_Loaded(expander, null!);
        }

        // by expander, the token of its Visibility callback;
        // the handlers live on the expander only while it is in the tree, so a kept one never holds a closed page
        private static readonly Dictionary<SettingsExpander, long> VisibilityTokens = [];

        // the expander entered the tree: hooks its Expanded event and its Visibility
        private static void Expander_Loaded(object sender, RoutedEventArgs e)
        {
            var expander = (SettingsExpander)sender;
            if (VisibilityTokens.ContainsKey(expander)) return;

            expander.Expanded += Expander_Expanded;
            // Visibility has no changed event; the token unregisters it
            VisibilityTokens[expander] = expander.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) =>
            {
                if (expander.Visibility == Visibility.Visible) Refresh(expander);
            });
        }

        // the expander left the tree: unhooks both
        private static void Expander_Unloaded(object sender, RoutedEventArgs e)
        {
            var expander = (SettingsExpander)sender;
            if (!VisibilityTokens.Remove(expander, out long token)) return;

            expander.Expanded -= Expander_Expanded;
            expander.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, token);
        }

        // the expander was opened: its items are laid out again
        private static void Expander_Expanded(object? sender, EventArgs e) => Refresh((SettingsExpander)sender!);

        // lays the items of the expander out again, after the current layout and animation pass, not in the middle of it
        private static void Refresh(SettingsExpander expander)
        {
            expander.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                List<ItemsRepeater> repeaters = [];
                Collect(expander, repeaters, insideItems: false);
                foreach (ItemsRepeater repeater in repeaters) repeater.InvalidateMeasure();
            });
        }

        // collects the items repeater of the expander, and the first repeater down each branch of its items;
        // deeper ones are laid out by those
        private static void Collect(DependencyObject parent, List<ItemsRepeater> repeaters, bool insideItems)
        {
            for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(parent, index);
                if (child is ItemsRepeater repeater)
                {
                    repeaters.Add(repeater);
                    if (insideItems || repeater.Name != "PART_ItemsRepeater") continue;
                    Collect(repeater, repeaters, insideItems: true);
                    continue;
                }
                Collect(child, repeaters, insideItems);
            }
        }
    }
}
