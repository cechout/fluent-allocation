using System;
using System.Threading.Tasks;
using FluentAllocation.Controls;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // the start of a new tab: new, open, import, the templates and the recent projects, on the session of that tab;
    // the recent list is read again whenever the tab shows it
    public sealed partial class StartPage : Page
    {
        private const string ChevronUp = "\uE70E";
        private const string ChevronDown = "\uE70D";

        public StartViewModel ViewModel { get; }

        public StartPage(ProjectSession session)
        {
            ViewModel = new StartViewModel(session, App.FileDialogs, SettingsService.Instance, templates: ProjectTemplates.All);
            this.InitializeComponent();
            ViewModel.ShowImport = ShowImportAsync;
            ShowSections();
            Loaded += (_, _) =>
            {
                ViewModel.RefreshRecent();
                ShowSections();
            };
        }

        // === sections ===

        // folded or open as last left, in every start tab
        private void ShowSections()
        {
            ShowSection(TemplateList, TemplatesChevron, TemplatesTitle, !SettingsService.Instance.TemplatesCollapsed);
            ShowSection(RecentBody, RecentChevron, RecentTitle, !SettingsService.Instance.RecentCollapsed);
        }

        private static void ShowSection(UIElement body, FontIcon chevron, Button title, bool open)
        {
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Glyph = open ? ChevronUp : ChevronDown;
            AutomationProperties.SetItemStatus(title, open ? "Expanded" : "Collapsed");
        }

        private void TemplatesTitle_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.TemplatesCollapsed = !SettingsService.Instance.TemplatesCollapsed;
            ShowSections();
        }

        private void RecentTitle_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.RecentCollapsed = !SettingsService.Instance.RecentCollapsed;
            ShowSections();
        }

        // === lists ===

        private async void TemplateList_ItemClick(object sender, ItemClickEventArgs e)
        {
            await ViewModel.CreateFromTemplateCommand.ExecuteAsync((TemplateItem)e.ClickedItem);
        }

        private void RecentList_ItemClick(object sender, ItemClickEventArgs e)
        {
            ViewModel.OpenRecentCommand.Execute((RecentProjectItem)e.ClickedItem);
        }

        // a file dropped onto the window can start an import in a tab that is not laid out yet; the dialog needs its root
        private async Task<bool> ShowImportAsync(ImportViewModel import)
        {
            if (XamlRoot == null)
            {
                var loaded = new TaskCompletionSource();
                void OnLoaded(object sender, RoutedEventArgs e)
                {
                    Loaded -= OnLoaded;
                    loaded.TrySetResult();
                }
                Loaded += OnLoaded;
                await loaded.Task;
            }

            var dialog = new ImportDialog(import) { XamlRoot = this.XamlRoot, RequestedTheme = DialogTheme.For(this.XamlRoot) };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
    }
}
