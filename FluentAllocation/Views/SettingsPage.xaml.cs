using FluentAllocation.Controls;
using FluentAllocation.Distribution;
using FluentAllocation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace FluentAllocation.Views
{
    // the settings page:
    // built anew each time its tab opens, so it reads the settings as they are then
    // - about and open source section: the update pill and the update card follow the update service while the page shows
    public sealed partial class SettingsPage : Page
    {
        // === fields ===

        // update card: the fill of the state badge per state
        // (the states with the accent color take AccentColor)
        private static readonly Color SuccessColor = Color.FromArgb(0xFF, 0x4C, 0xA2, 0x2E);
        private static readonly Color CautionColor = Color.FromArgb(0xFF, 0xC1, 0x8A, 0x1B);
        private static readonly Color CriticalColor = Color.FromArgb(0xFF, 0xC4, 0x3E, 0x1C);
        private static readonly Color NeutralColor = Color.FromArgb(0xFF, 0x6B, 0x6B, 0x6B);
        private static readonly Color AccentFallbackColor = Color.FromArgb(0xFF, 0x00, 0x78, 0xD4); // the accent color of WinUI


        // === constructor ===

        public SettingsViewModel ViewModel { get; } = new SettingsViewModel();

        public SettingsPage()
        {
            this.InitializeComponent();
            // about and open source section: the items of both expanders are drawn again where a quick collapse left them blank
            SettingsExpanderRepaintFix.Attach(AppInfoExpander);
            SettingsExpanderRepaintFix.Attach(LibrariesExpander);

            // follows the update service only while shown, since every opening of the tab builds a new page
            Loaded += (_, _) =>
            {
                UpdateService.Instance.UpdateStateChanged += RefreshUpdateState;
                RefreshUpdateState();
            };
            Unloaded += (_, _) => UpdateService.Instance.UpdateStateChanged -= RefreshUpdateState;
        }


        // === about and open source section ===

        // draws the update pill and the update card from the state of UpdateService
        private void RefreshUpdateState()
        {
            UpdateService service = UpdateService.Instance;

            string versionLabel = UpdateService.VersionLabel(service.Latest?.Version);
            UpdatePillText.Text = versionLabel.Length > 0 ? versionLabel : "Update";
            UpdatePillButton.Visibility = service.IsUpdateAvailable ? Visibility.Visible : Visibility.Collapsed;

            bool checking = service.UiState == UpdateUiState.Checking;
            UpdateCheckingRing.IsActive = checking;
            UpdateCheckingRing.Visibility = checking ? Visibility.Visible : Visibility.Collapsed;
            UpdateBadge.Visibility = checking ? Visibility.Collapsed : Visibility.Visible;
            UpdateStatusCard.IsEnabled = !checking;

            string lastChecked = service.LastCheckedAt.HasValue
                ? $"Last checked {service.LastCheckedAt.Value:g}"
                : "Not checked yet";

            switch (service.UiState)
            {
                case UpdateUiState.UpToDate:
                    SetUpdateState("\uE73E", SuccessColor, "You are up to date", lastChecked);
                    break;

                case UpdateUiState.Checking:
                    SetUpdateState("\uE895", AccentColor(), "Checking for updates", "");
                    break;

                case UpdateUiState.UpdateAvailable:
                    // (a store update GitHub cannot name has no version)
                    SetUpdateState("\uE896", AccentColor(), "Update available", versionLabel.Length > 0
                        ? $"{versionLabel} is ready to install"
                        : "A new version is ready to install");
                    break;

                case UpdateUiState.Skipped:
                    SetUpdateState("\uE7BA", CautionColor, $"{UpdateService.VersionLabel(service.SkippedVersion)} skipped",
                        "Select to install it anyway");
                    break;

                case UpdateUiState.Failed:
                    SetUpdateState("\uE711", CriticalColor, "Check failed", AppDistribution.SupportsSelfUpdate
                        ? "Could not reach GitHub, select to try again"
                        : "Could not reach the Microsoft Store, select to try again");
                    break;

                default:
                    SetUpdateState("\uE895", NeutralColor, "Check for updates", lastChecked);
                    break;
            }
        }

        private void SetUpdateState(string glyph, Color color, string title, string description)
        {
            UpdateBadgeIcon.Glyph = glyph;
            UpdateBadge.Background = new SolidColorBrush(color);
            UpdateStatusCard.Header = title;
            UpdateStatusCard.Description = description;
        }

        // the accent color of Windows; the WinUI default when it cannot be read
        private static Color AccentColor() =>
            Application.Current.Resources.TryGetValue("SystemAccentColor", out object value) && value is Color color
                ? color
                : AccentFallbackColor;

        // update card: a click does what its state offers:
        // - an update waits: opens the update dialog
        // - a version is skipped: takes the skip back and opens the update dialog
        // - any other state: checks for an update
        private async void UpdateStatusCard_Click(object sender, RoutedEventArgs e)
        {
            UpdateService service = UpdateService.Instance;

            switch (service.UiState)
            {
                case UpdateUiState.UpdateAvailable:
                    await UpdateDialog.ShowAsync(XamlRoot, service.Latest);
                    break;

                case UpdateUiState.Skipped:
                    service.ClearSkippedVersion();
                    await UpdateDialog.ShowAsync(XamlRoot, service.Latest);
                    break;

                default:
                    await service.CheckAsync();
                    break;
            }
        }

        // update pill: opens the update dialog
        private async void UpdatePillButton_Click(object sender, RoutedEventArgs e)
        {
            await UpdateDialog.ShowAsync(XamlRoot, UpdateService.Instance.Latest);
        }
    }
}
