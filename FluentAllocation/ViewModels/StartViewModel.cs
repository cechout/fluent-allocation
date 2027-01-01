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
    // one row of the recent list: the path of a project, its file name without the extension, its folder and its opened label
    public sealed record RecentProjectItem(string Path, string Name, string Folder, string OpenedLabel);

    // one row of the templates list: the name of a template, its template detail and the project a copy is made from
    public sealed record TemplateItem(string Name, string Detail, Project Project);

    // the view model of the start page:
    // every way into a project; each ends with the project open in the session of the tab
    // - tiles: a new project, an open one, an import
    // - templates list: a copy of a template
    // - recent list: a project opened before
    // - error bar: why one of them failed
    public partial class StartViewModel : ObservableObject
    {
        // === fields ===

        private readonly ProjectSession _session;
        private readonly IFileDialogService _fileDialogs;
        private readonly IRecentProjects _recent; // the recent projects as the settings keep them
        private readonly Func<DateTime> _now; // the clock the opened labels are told against


        // === constructor ===

        // now: the clock; DateTime.Now unless a test sets it
        // templates: the projects of the templates list; none in a test that does not ask for them
        public StartViewModel(ProjectSession session, IFileDialogService fileDialogs, IRecentProjects recent, Func<DateTime>? now = null, IEnumerable<ProjectTemplate>? templates = null)
        {
            _session = session;
            _fileDialogs = fileDialogs;
            _recent = recent;
            _now = now ?? (() => DateTime.Now);
            foreach (ProjectTemplate template in templates ?? []) Templates.Add(new TemplateItem(template.Name, Detail(template.Project), template.Project));
            RefreshRecent();
        }


        // === error bar ===

        // the message of the error bar; empty while nothing failed
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasError))]
        public partial string ErrorMessage { get; set; } = string.Empty;

        public bool HasError => ErrorMessage.Length > 0;

        // the error bar was closed
        [RelayCommand]
        private void DismissError() => ErrorMessage = string.Empty;


        // === tiles ===

        // set by the page: shows the import dialog and answers whether it was confirmed
        public Func<ImportViewModel, Task<bool>>? ShowImport { get; set; }

        // new-tile: asks where to save and makes an empty project there
        [RelayCommand]
        private async Task NewProjectAsync()
        {
            string? path = await _fileDialogs.PickToSaveAsync(FileKind.Project, "Allocation");
            if (path != null) Try(() => _session.Create(path, Project.Empty));
        }

        // open-tile: asks for a project file and opens it
        [RelayCommand]
        private async Task OpenProjectAsync()
        {
            string? path = await _fileDialogs.PickToOpenAsync(FileKind.Project);
            if (path != null) Try(() => _session.Open(path));
        }

        // import-tile: shows the import dialog, empty
        [RelayCommand]
        private Task ImportAsync() => ImportFromAsync(null);

        // a project file dropped onto the window: opens it
        public void OpenFile(string path) => Try(() => _session.Open(path));

        // a workbook or csv files dropped onto the window: shows the import dialog filled with them
        public Task ImportFilesAsync(IReadOnlyList<string> paths) => ImportFromAsync(paths);

        // shows the import dialog, filled with paths where there are any;
        // once it is confirmed, asks where to save and makes a project there from what the dialog read
        // (nothing happens while no page has set ShowImport)
        private async Task ImportFromAsync(IReadOnlyList<string>? paths)
        {
            if (ShowImport == null) return;

            using var import = new ImportViewModel(_fileDialogs);
            if (paths != null) import.Fill(paths);
            if (!await ShowImport(import) || import.Input == null || import.Layout == null) return;

            string? path = await _fileDialogs.PickToSaveAsync(FileKind.Project, import.SuggestedName);
            if (path != null) Try(() => _session.Create(path, Project.FromImport(import.Input, import.Layout)));
        }


        // === templates section ===

        public ObservableCollection<TemplateItem> Templates { get; } = [];

        public bool HasTemplates => Templates.Count > 0;

        // a row of the templates list was clicked:
        // asks where to save, with the name of the template suggested, and makes a project with its content there
        // (the template itself stays as it is)
        [RelayCommand]
        private async Task CreateFromTemplateAsync(TemplateItem template)
        {
            string? path = await _fileDialogs.PickToSaveAsync(FileKind.Project, template.Name);
            if (path != null) Try(() => _session.Create(path, template.Project));
        }

        // the template detail of a project, its counts:
        // 24 participants, 8 options, 3 priorities → "24 participants · 8 options · 3 wishes"
        // 1 participant, 1 option, 1 priority      → "1 participant · 1 option · 1 wish"
        private static string Detail(Project project)
        {
            static string Count(int count, string one, string many) => $"{count.ToString(CultureInfo.CurrentCulture)} {(count == 1 ? one : many)}";
            return string.Join(" · ",
                Count(project.Data.Participants.Count, "participant", "participants"),
                Count(project.Data.Options.Count, "option", "options"),
                Count(project.Rules.PriorityCount, "wish", "wishes"));
        }


        // === recent section ===

        public ObservableCollection<RecentProjectItem> RecentProjects { get; } = [];

        // the recent list is empty, so the recent hint shows in its place
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasRecent))]
        public partial bool HasNoRecent { get; set; }

        public bool HasRecent => !HasNoRecent;

        // a row of the recent list was clicked: opens its project
        // (a project whose file is gone leaves the recent list, and the error bar says so)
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

        // fills the recent list from the settings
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

        // the opened label of a project, in the time and date format of the current culture (here de-DE):
        // opened today         → "Today, 14:05"
        // opened any other day → "28.12.2026"
        private string OpenedLabel(DateTime openedAt)
        {
            return openedAt.Date == _now().Date
                ? $"Today, {openedAt.ToString("t", CultureInfo.CurrentCulture)}"
                : openedAt.ToString("d", CultureInfo.CurrentCulture);
        }


        // === private helpers ===

        // runs one way into a project:
        // - it fails with a message meant for the user: the error bar shows the message
        // - it works: the error bar clears
        // the recent list is filled again either way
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
    }
}
