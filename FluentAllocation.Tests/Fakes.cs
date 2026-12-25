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
}
