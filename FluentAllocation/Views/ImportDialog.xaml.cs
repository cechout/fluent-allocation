using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace FluentAllocation.Views
{
    // the import dialog:
    // the start page owns its view model and reads the result off that view model
    public sealed partial class ImportDialog : ContentDialog
    {
        public ImportViewModel ViewModel { get; }

        public ImportDialog(ImportViewModel viewModel)
        {
            ViewModel = viewModel;
            this.InitializeComponent();
        }
    }
}
