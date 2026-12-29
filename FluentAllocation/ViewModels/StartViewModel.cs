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

    // a template on the start page: its name, and what it holds in one line
    public sealed record TemplateItem(string Name, string Detail, Project Project);

    // the start page:
    // a new project, an open one, an import, a copy of a template, and the recent projects; each ends with the
    // project open in the session
    public partial class StartViewModel : ObservableObject
    {
        // === fields ===

        private readonly ProjectSession _session;
        private readonly IFileDialogService _fileDialogs;
        private readonly IRecentProjects _recent;
        private readonly Func<DateTime> _now;


        // === constructor ===

        // templates are the projects offered to start from, none in a test that does not ask for them
        public StartViewModel(ProjectSession session, IFileDialogService fileDialogs, IRecentProjects recent, Func<DateTime>? now = null, IEnumerable<ProjectTemplate>? templates = null)
        {
            _session = session;
            _fileDialogs = fileDialogs;
            _recent = recent;
            _now = now ?? (() => DateTime.Now);
            foreach (ProjectTemplate template in templates ?? []) Templates.Add(new TemplateItem(template.Name, Detail(template.Project), template.Project));
            RefreshRecent();
        }


        // === state ===

        public ObservableCollection<RecentProjectItem> RecentProjects { get; } = [];

        public ObservableCollection<TemplateItem> Templates { get; } = [];

        public bool HasTemplates => Templates.Count > 0;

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

        // a new project file with the content of the template, under the name picked for it; the template itself
        // stays as it is
        [RelayCommand]
        private async Task CreateFromTemplateAsync(TemplateItem template)
        {
            string? path = await _fileDialogs.PickToSaveAsync(FileKind.Project, template.Name);
            if (path != null) Try(() => _session.Create(path, template.Project));
        }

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

        // "24 participants · 8 options · 3 wishes"
        private static string Detail(Project project)
        {
            static string Count(int count, string one, string many) => $"{count.ToString(CultureInfo.CurrentCulture)} {(count == 1 ? one : many)}";
            return string.Join(" · ",
                Count(project.Data.Participants.Count, "participant", "participants"),
                Count(project.Data.Options.Count, "option", "options"),
                Count(project.Rules.PriorityCount, "wish", "wishes"));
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
