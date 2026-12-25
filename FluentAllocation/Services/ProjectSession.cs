using System;
using System.IO;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;

namespace FluentAllocation.Services
{
    // the open project of a window and its file:
    // a project is saved where it was created and then after every change, so there is no save button and
    // nothing to lose; Changed tells the pages, Opened the shell
    public sealed class ProjectSession
    {
        // === fields ===

        private readonly IRecentProjects _recent;
        private readonly Func<DateTime> _now;
        private ProjectFileData? _data; // what the file held, so the fields of a newer version survive a save


        // === constructor ===

        public ProjectSession(IRecentProjects recent, Func<DateTime>? now = null)
        {
            _recent = recent;
            _now = now ?? (() => DateTime.Now);
        }


        // === events ===

        // a project was created or opened; the pages start over
        public event Action? Opened;

        // the open project changed and was saved
        public event Action? Changed;


        // === state ===

        public Project? Project { get; private set; }
        public string? FilePath { get; private set; }
        public bool IsOpen => Project != null;

        // the file name, which is what the project is called everywhere
        public string Name => FilePath == null ? string.Empty : Path.GetFileNameWithoutExtension(FilePath);


        // === public api ===

        // writes the new project to its file at once; nothing is open when that fails
        public void Create(string path, Project project)
        {
            ProjectFileData data = ProjectFile.Save(path, project);
            Show(path, project, data);
        }

        public void Open(string path)
        {
            (Project project, ProjectFileData data) = ProjectFile.Load(path);
            Show(path, project, data);
        }

        // the change is kept even when the save fails, and the error goes to the caller
        public void Update(Func<Project, Project> change)
        {
            if (Project == null || FilePath == null) return;

            Project = change(Project);
            try
            {
                _data = ProjectFile.Save(FilePath, Project, _data);
            }
            finally
            {
                Changed?.Invoke();
            }
        }

        // the project as it is now, under a new name; the open file stays the open one
        public void SaveCopy(string path)
        {
            if (Project != null) ProjectFile.Save(path, Project, _data);
        }


        // === private helpers ===

        private void Show(string path, Project project, ProjectFileData data)
        {
            Project = project;
            FilePath = path;
            _data = data;
            _recent.AddRecent(path, _now());
            Opened?.Invoke();
        }
    }
}
