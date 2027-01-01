using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;

namespace FluentAllocation.ViewModels
{
    // the view model of the settings page:
    // - general section: the theme and where the numbers of a table stand, read from and written straight to SettingsService
    // - about and open source section: the version and whether the app checks for updates on startup
    public partial class SettingsViewModel : ObservableObject
    {
        // === general section ===

        // settings card "App Theme": the theme as its index in the combo box, whose items stand in the order of AppTheme
        [ObservableProperty]
        public partial int ThemeIndex { get; set; } = (int)SettingsService.Instance.AppTheme;

        // another theme was picked: the settings take it at once
        partial void OnThemeIndexChanged(int value)
        {
            // -1 while the combo box is being built
            if (value >= 0) SettingsService.Instance.AppTheme = (AppTheme)value;
        }

        // settings card "Numbers in Tables":
        // the alignment as its index in the combo box, whose items stand in the order of NumberAlignment
        [ObservableProperty]
        public partial int NumberAlignmentIndex { get; set; } = (int)SettingsService.Instance.NumberAlignment;

        // another alignment was picked: the settings take it at once
        // (-1 while the combo box is being built, as in OnThemeIndexChanged)
        partial void OnNumberAlignmentIndexChanged(int value)
        {
            if (value >= 0) SettingsService.Instance.NumberAlignment = (NumberAlignment)value;
        }


        // === about and open source section ===

        public string VersionLabel { get; } = FormatVersion(); // the version at the right of the expander "Fluent Allocation"

        // settings card "Check for Updates on Startup"
        [ObservableProperty]
        public partial bool CheckUpdatesOnStartup { get; set; } = SettingsService.Instance.CheckUpdatesOnStartup;

        // switched on or off: the settings take it at once
        partial void OnCheckUpdatesOnStartupChanged(bool value) => SettingsService.Instance.CheckUpdatesOnStartup = value;

        // the version of the app, read off the assembly, which the SDK stamps from Version in the csproj:
        // 2.1.0.0 → "v2.1.0"
        // (empty where the assembly carries no version)
        private static string FormatVersion()
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version;
            return version == null ? string.Empty : $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }
}
