using System;
using System.Threading.Tasks;
using FluentAllocation.Persistence.Services;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace FluentAllocation.Views
{
    // the start page; cached, and the recent list is read again on every visit
    public sealed partial class StartPage : Page
    {
        public StartViewModel ViewModel { get; } = new StartViewModel(App.Session, App.FileDialogs, SettingsService.Instance);

        public StartPage()
        {
            this.InitializeComponent();
            ViewModel.ShowImport = ShowImportAsync;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ViewModel.RefreshRecent();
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
