using System;
using System.Threading.Tasks;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // the start of a new tab: new, open, import, the templates and the recent projects, on the session of that tab;
    // the recent list is read again whenever the tab shows it
    public sealed partial class StartPage : Page
    {
        public StartViewModel ViewModel { get; }

        public StartPage(ProjectSession session)
        {
            ViewModel = new StartViewModel(session, App.FileDialogs, SettingsService.Instance, templates: ProjectTemplates.All);
            this.InitializeComponent();
            ViewModel.ShowImport = ShowImportAsync;
            Loaded += (_, _) => ViewModel.RefreshRecent();
        }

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

            var dialog = new ImportDialog(import) { XamlRoot = this.XamlRoot };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
    }
}
