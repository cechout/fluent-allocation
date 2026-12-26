using System;
using System.Collections.Generic;

namespace FluentAllocation.Persistence.Models
{
    public enum AppTheme
    {
        System,
        Light,
        Dark
    }

    // the shape of settings.json; the initial values are the defaults
    public class AppSettingsData
    {
        public AppTheme AppTheme { get; set; } = AppTheme.System;

        // the most recent first
        public List<RecentProjectData> RecentProjects { get; set; } = [];
    }

    public class RecentProjectData
    {
        public string Path { get; set; } = string.Empty;
        public DateTime OpenedAt { get; set; }
    }
}
