using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using FluentAllocation.Persistence.Models;
using FluentAllocation.Persistence.Services;
using FluentAllocation.Services;

namespace FluentAllocation.Tests
{
    // the pickers as a queue of answers, and the calls they got
    public sealed class FakeDialogs : IFileDialogService
    {
        public Queue<string?> Answers { get; } = new Queue<string?>();
        public List<string> Calls { get; } = new List<string>();

        public Task<string?> PickToOpenAsync(FileKind kind)
        {
            Calls.Add($"open {kind}");
            return Task.FromResult(Answers.Dequeue());
        }

        public Task<string?> PickToSaveAsync(FileKind kind, string suggestedName)
        {
            Calls.Add($"save {kind} {suggestedName}");
            return Task.FromResult(Answers.Dequeue());
        }
    }

    // the recent projects in memory, the most recent first
    public sealed class FakeRecent : IRecentProjects
    {
        private readonly List<RecentProjectData> _items = [];

        public IReadOnlyList<RecentProjectData> RecentProjects => _items;

        public void AddRecent(string path, DateTime openedAt)
        {
            _items.RemoveAll(item => item.Path == path);
            _items.Insert(0, new RecentProjectData { Path = path, OpenedAt = openedAt });
        }

        public void RemoveRecent(string path) => _items.RemoveAll(item => item.Path == path);
    }

    // the views of the projects in memory, as the settings keep them
    public sealed class FakeViews : IProjectViews
    {
        public Dictionary<string, ProjectViewData> Views { get; } = [];

        public int Saves { get; private set; }

        public ProjectViewData? ViewOf(string path) => Views.GetValueOrDefault(path);

        public void SaveView(ProjectViewData view)
        {
            Views[view.Path] = view;
            Saves++;
        }

        public void MoveView(string oldPath, string newPath)
        {
            if (!Views.Remove(oldPath, out ProjectViewData? view)) return;
            view.Path = newPath;
            Views[newPath] = view;
        }
    }
}
