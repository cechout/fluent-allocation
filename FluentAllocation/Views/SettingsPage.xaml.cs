using FluentAllocation.Controls;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // the settings page:
    // built anew each time its tab opens, so it reads the settings as they are then
    public sealed partial class SettingsPage : Page
    {
        public SettingsViewModel ViewModel { get; } = new SettingsViewModel();

        public SettingsPage()
        {
            this.InitializeComponent();
            // about and open source section: the items of both expanders are drawn again where a quick collapse left them blank
            SettingsExpanderRepaintFix.Attach(AppInfoExpander);
            SettingsExpanderRepaintFix.Attach(LibrariesExpander);
        }
    }
}
