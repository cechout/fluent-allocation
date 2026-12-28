using System;
using System.Threading.Tasks;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // the start of a new tab: new, open, import and the recent projects, on the session of that tab;
    // the recent list is read again whenever the tab shows it
    public sealed partial class StartPage : Page
    {
        public StartViewModel ViewModel { get; }

        public StartPage(ProjectSession session)
        {
            ViewModel = new StartViewModel(session, App.FileDialogs, SettingsService.Instance);
            this.InitializeComponent();
            ViewModel.ShowImport = ShowImportAsync;
            Loaded += (_, _) => ViewModel.RefreshRecent();
        }

        private void RecentList_ItemClick(object sender, ItemClickEventArgs e)
        {
            ViewModel.OpenRecentCommand.Execute((RecentProjectItem)e.ClickedItem);
        }

        private async Task<bool> ShowImportAsync(ImportViewModel import)
        {
            var dialog = new ImportDialog(import) { XamlRoot = this.XamlRoot };
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
    }
}
