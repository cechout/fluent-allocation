using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;

namespace FluentAllocation.ViewModels
{
    public sealed record RecentProjectItem(string Path, string Name, string Folder, string OpenedLabel);

    // the start page:
    // a new project, an open one, an import, and the recent projects; each ends with the project open in the session
    public partial class StartViewModel : ObservableObject
    {
        // === fields ===

        private readonly ProjectSession _session;
        private readonly IFileDialogService _fileDialogs;
        private readonly IRecentProjects _recent;
        private readonly Func<DateTime> _now;


        // === constructor ===

        public StartViewModel(ProjectSession session, IFileDialogService fileDialogs, IRecentProjects recent, Func<DateTime>? now = null)
        {
            _session = session;
            _fileDialogs = fileDialogs;
            _recent = recent;
            _now = now ?? (() => DateTime.Now);
            RefreshRecent();
        }


        // === state ===

        public ObservableCollection<RecentProjectItem> RecentProjects { get; } = [];

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasRecent))]
        public partial bool HasNoRecent { get; set; }

        public bool HasRecent => !HasNoRecent;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasError))]
        public partial string ErrorMessage { get; set; } = string.Empty;

        public bool HasError => ErrorMessage.Length > 0;

        // set by the page: shows the import dialog and answers whether it was confirmed
        public Func<ImportViewModel, Task<bool>>? ShowImport { get; set; }


        // === commands ===

        [RelayCommand]
        private async Task NewProjectAsync()
        {
            string? path = await _fileDialogs.PickToSaveAsync(FileKind.Project, "Allocation");
            if (path != null) Try(() => _session.Create(path, Project.Empty));
        }

        [RelayCommand]
        private async Task OpenProjectAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Project);
            if (path != null) Try(() => _session.Open(path));
        }

        [RelayCommand]
        private Task ImportAsync() => ImportFromAsync(null);

        // a project file dropped onto the window
        public void OpenFile(string path) => Try(() => _session.Open(path));

        // a workbook or csv files dropped onto the window, filled into the import dialog
        public Task ImportFilesAsync(IReadOnlyList<string> paths) => ImportFromAsync(paths);

        private async Task ImportFromAsync(IReadOnlyList<string>? paths)
        {
            if (ShowImport == null) return;

            using var import = new ImportViewModel(_fileDialogs);
            if (paths != null) import.Fill(paths);
            if (!await ShowImport(import) || import.Input == null || import.Layout == null) return;

            string? path = await _fileDialogs.PickToSaveAsync(FileKind.Project, import.SuggestedName);
            if (path != null) Try(() => _session.Create(path, Project.FromImport(import.Input, import.Layout)));
        }

        // a project that is gone leaves the list
        [RelayCommand]
        private void OpenRecent(RecentProjectItem item)
        {
            if (!File.Exists(item.Path))
            {
                _recent.RemoveRecent(item.Path);
                ErrorMessage = $"\"{item.Name}\" no longer exists at {item.Folder}.";
                RefreshRecent();
                return;
            }

            Try(() => _session.Open(item.Path));
        }

        [RelayCommand]
        private void DismissError() => ErrorMessage = string.Empty;


        // === private helpers ===

        private void Try(Action action)
        {
            try
            {
                action();
                ErrorMessage = string.Empty;
            }
            catch (AllocationException exception)
            {
                ErrorMessage = exception.Message;
            }

            RefreshRecent();
        }

        public void RefreshRecent()
        {
            RecentProjects.Clear();
            foreach (RecentProjectData item in _recent.RecentProjects)
            {
                RecentProjects.Add(new RecentProjectItem(
                    item.Path,
                    Path.GetFileNameWithoutExtension(item.Path),
                    Path.GetDirectoryName(item.Path) ?? string.Empty,
                    OpenedLabel(item.OpenedAt)));
            }

            HasNoRecent = RecentProjects.Count == 0;
        }

        // today with the time, any other day with the date
        private string OpenedLabel(DateTime openedAt)
        {
            return openedAt.Date == _now().Date
                ? $"Today, {openedAt.ToString("t", CultureInfo.CurrentCulture)}"
                : openedAt.ToString("d", CultureInfo.CurrentCulture);
        }
    }
}
