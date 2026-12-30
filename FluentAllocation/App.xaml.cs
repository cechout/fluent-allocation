using System.Collections.Generic;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace FluentAllocation
{
    // the app: one window, which opens the project files a start names, its own or one handed over by a later start
    public partial class App : Application
    {
        private static MainWindow? _window;
        private static DispatcherQueue? _dispatcher;

        // set by MainWindow, which the pickers belong to
        public static IFileDialogService FileDialogs { get; set; } = null!;

        public App()
        {
            InitializeComponent();

            PersistenceService.Initialize(AppDataFolder.Resolve());
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            // the settings are loaded before the window reads its theme
            SettingsService.Instance.LoadFromData(PersistenceService.Instance.LoadSettings());

            _dispatcher = DispatcherQueue.GetForCurrentThread();
            _window = new MainWindow();
            _window.Activate();
            _window.OpenFiles(ActivationFiles.Of(AppInstance.GetCurrent().GetActivatedEventArgs()));
        }

        // a later start of the app, handed over by Program; it arrives on a thread of its own
        public static void OpenActivation(AppActivationArguments args)
        {
            IReadOnlyList<string> paths = ActivationFiles.Of(args);
            _dispatcher?.TryEnqueue(() =>
            {
                _window?.OpenFiles(paths);
                _window?.BringToFront();
            });
        }
    }
}
