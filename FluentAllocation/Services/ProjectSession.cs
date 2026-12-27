using System;
using System.Collections.Generic;
using System.IO;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;

namespace FluentAllocation.Services
{
    // the open project of a tab and its file:
    // a project is saved where it was created and then after every change, so there is no save button and
    // nothing to lose; every change goes on one undo stack, as the whole project before it
    public sealed class ProjectSession
    {
        // === fields ===

        public const int UndoDepth = 100; // the changes undo reaches back; first cut

        private readonly LinkedList<Project> _undo = new(); // the newest last, so the oldest can be dropped
        private readonly Stack<Project> _redo = new();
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

        // the open project changed and was saved, through an edit, an undo or a redo
        public event Action? Changed;

        // an undo or a redo put an earlier project back; the pages show it again
        public event Action? Reverted;


        // === state ===

        public Project? Project { get; private set; }
        public string? FilePath { get; private set; }
        public bool IsOpen => Project != null;
        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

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

            _undo.AddLast(Project);
            if (_undo.Count > UndoDepth) _undo.RemoveFirst();
            _redo.Clear();
            Project = change(Project);
            Save();
        }

        public void Undo()
        {
            if (Project == null || _undo.Last == null) return;

            _redo.Push(Project);
            Project = _undo.Last.Value;
            _undo.RemoveLast();
            Revert();
        }

        public void Redo()
        {
            if (Project == null || _redo.Count == 0) return;

            _undo.AddLast(Project);
            Project = _redo.Pop();
            Revert();
        }

        // the project as it is now, under a new name; the open file stays the open one
        public void SaveCopy(string path)
        {
            if (Project != null) ProjectFile.Save(path, Project, _data);
        }


        // === private helpers ===

        // the change is kept even when the save fails, and the error goes to the caller
        private void Save()
        {
            try
            {
                _data = ProjectFile.Save(FilePath!, Project!, _data);
            }
            finally
            {
                Changed?.Invoke();
            }
        }

        private void Revert()
        {
            try
            {
                Save();
            }
            finally
            {
                Reverted?.Invoke();
            }
        }

        private void Show(string path, Project project, ProjectFileData data)
        {
            _undo.Clear();
            _redo.Clear();
            Project = project;
            FilePath = path;
            _data = data;
            _recent.AddRecent(path, _now());
            Opened?.Invoke();
        }
    }
}
