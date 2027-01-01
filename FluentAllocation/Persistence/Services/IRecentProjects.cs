using System;
using System.Collections.Generic;
using FluentAllocation.Persistence.Models;

namespace FluentAllocation.Persistence.Services
{
    // the recent list of the start page, behind an interface so the session and its tests need no settings file
    public interface IRecentProjects
    {
        IReadOnlyList<RecentProjectData> RecentProjects { get; }
        void AddRecent(string path, DateTime openedAt);
        void RemoveRecent(string path);
    }
}
