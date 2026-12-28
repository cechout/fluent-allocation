using FluentAllocation.Controls;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // the settings page; not cached, so it reads the settings fresh each time its tab opens
    public sealed partial class SettingsPage : Page
    {
        public SettingsViewModel ViewModel { get; } = new SettingsViewModel();

        public SettingsPage()
        {
            this.InitializeComponent();
            SettingsExpanderRepaintFix.Attach(AppInfoExpander);
            SettingsExpanderRepaintFix.Attach(LibrariesExpander);
        }
    }
}
