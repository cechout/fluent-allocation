using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;

namespace FluentAllocation.ViewModels
{
    // the settings page:
    // the theme and where the numbers of a table stand, read from and written straight to SettingsService, and the
    // version for the about section
    public partial class SettingsViewModel : ObservableObject
    {
        // the theme as the index of its entry in the combo box, which lists AppTheme in order
        [ObservableProperty]
        public partial int ThemeIndex { get; set; } = (int)SettingsService.Instance.AppTheme;

        // the alignment as the index of its entry in the combo box, which lists NumberAlignment in order
        [ObservableProperty]
        public partial int NumberAlignmentIndex { get; set; } = (int)SettingsService.Instance.NumberAlignment;

        // vx.y.z, read off the assembly, which the SDK stamps from Version in the csproj
        public string VersionLabel { get; } = FormatVersion();

        partial void OnThemeIndexChanged(int value)
        {
            // -1 while the combo box is being built
            if (value >= 0) SettingsService.Instance.AppTheme = (AppTheme)value;
        }

        partial void OnNumberAlignmentIndexChanged(int value)
        {
            if (value >= 0) SettingsService.Instance.NumberAlignment = (NumberAlignment)value;
        }

        private static string FormatVersion()
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            return version == null ? string.Empty : $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }
}
