using System.Collections.Generic;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace FluentAllocation
{
    // the app:
    // one window, which opens the project files a start of the app names:
    // its own start, or a later start that Program hands over
    public partial class App : Application
    {
        private static MainWindow? _window;
        private static DispatcherQueue? _dispatcher; // of the thread of the window, which a later start is passed to

        public static IFileDialogService FileDialogs { get; set; } = null!; // set by MainWindow, which the pickers belong to

        public App()
        {
            InitializeComponent();

            PersistenceService.Initialize(AppDataFolder.Resolve());
        }

        // the start of the app: shows the window and opens the project files the start names
        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            // the settings are loaded before the window reads its theme
            SettingsService.Instance.LoadFromData(PersistenceService.Instance.LoadSettings());

            _dispatcher = DispatcherQueue.GetForCurrentThread();
            _window = new MainWindow();
            _window.Activate();
            _window.OpenFiles(ActivationFiles.Of(AppInstance.GetCurrent().GetActivatedEventArgs()));
        }

        // ends the app for the update script, which waits for this process
        public static void ExitForUpdate() => _window?.ExitForUpdate();

        // a later start of the app, handed over by Program:
        // opens its project files in the window and brings the window to the front
        // (it arrives on a thread of its own, so both run on the thread of the window)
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
