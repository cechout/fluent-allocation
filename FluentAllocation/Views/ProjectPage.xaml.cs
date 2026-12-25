using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // the open project; cached, and its view model starts over whenever another project opens
    public sealed partial class ProjectPage : Page
    {
        // the run below the separator, which stays in place while the settings scroll; a first cut
        private const double RunAreaHeight = 56; // 8 + a 40 high button + 8

        public ProjectViewModel ViewModel { get; } = new ProjectViewModel(App.Session, App.FileDialogs);

        public ProjectPage()
        {
            this.InitializeComponent();
            RunArea.Height = RunAreaHeight;
        }

        public InfoBarSeverity ExportSeverity(bool failed) => failed ? InfoBarSeverity.Error : InfoBarSeverity.Success;
    }
}
