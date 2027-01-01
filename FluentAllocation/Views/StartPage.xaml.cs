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
    // the start page:
    // shows in a new tab, on the session of that tab, until a project is open in it
    // - import-tile: shows the import dialog
    // - section titles: fold their section and keep that in the settings
    // - templates list and recent list: hand a clicked row to the view model
    //
    // the recent list is read again whenever the tab shows the page
    public sealed partial class StartPage : Page
    {
        // --- chevron-icon of a section title ---
        private const string ChevronUp = "\uE70E"; // while its section is open
        private const string ChevronDown = "\uE70D"; // while its section is folded

        public StartViewModel ViewModel { get; }

        public StartPage(ProjectSession session)
        {
            ViewModel = new StartViewModel(session, App.FileDialogs, SettingsService.Instance, templates: ProjectTemplates.All);
            this.InitializeComponent();
            ViewModel.ShowImport = ShowImportAsync;
            ShowSections();

            // the tab shows the page: reads the recent list and the folded sections, which another start tab may have changed
            Loaded += (_, _) =>
            {
                ViewModel.RefreshRecent();
                ShowSections();
            };
        }


        // === tiles ===

        // import-tile:
        // shows the import dialog and answers whether it was confirmed
        //
        // waits for the page to load first: files dropped onto the window can start an import in a tab that is not
        // laid out yet, and the dialog needs the XamlRoot of the page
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


        // === templates section ===

        // section title of the templates section:
        // a click folds or opens the section, for every start tab and the next start of the app
        private void TemplatesTitle_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.TemplatesCollapsed = !SettingsService.Instance.TemplatesCollapsed;
            ShowSections();
        }

        // templates list: a click on a row makes a project from its template
        private async void TemplateList_ItemClick(object sender, ItemClickEventArgs e)
        {
            await ViewModel.CreateFromTemplateCommand.ExecuteAsync((TemplateItem)e.ClickedItem);
        }


        // === recent section ===

        // section title of the recent section:
        // a click folds or opens the section, for every start tab and the next start of the app
        private void RecentTitle_Click(object sender, RoutedEventArgs e)
        {
            SettingsService.Instance.RecentCollapsed = !SettingsService.Instance.RecentCollapsed;
            ShowSections();
        }

        // recent list: a click on a row opens its project
        private void RecentList_ItemClick(object sender, ItemClickEventArgs e)
        {
            ViewModel.OpenRecentCommand.Execute((RecentProjectItem)e.ClickedItem);
        }


        // === private helpers ===

        // shows the templates section and the recent section folded or open, as the settings have them
        private void ShowSections()
        {
            ShowSection(TemplateList, TemplatesChevron, TemplatesTitle, !SettingsService.Instance.TemplatesCollapsed);
            ShowSection(RecentBody, RecentChevron, RecentTitle, !SettingsService.Instance.RecentCollapsed);
        }

        // shows or hides what stands under a section title, turns its chevron-icon and tells a screen reader the state
        private static void ShowSection(UIElement body, FontIcon chevron, Button title, bool open)
        {
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Glyph = open ? ChevronUp : ChevronDown;
            AutomationProperties.SetItemStatus(title, open ? "Expanded" : "Collapsed");
        }
    }
}
