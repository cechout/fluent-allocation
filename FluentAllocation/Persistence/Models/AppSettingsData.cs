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

    // where the numbers of a table stand in their cells
    public enum NumberAlignment
    {
        Right,
        Left
    }

    // the shape of settings.json; the initial values are the defaults
    public class AppSettingsData
    {
        public AppTheme AppTheme { get; set; } = AppTheme.System;

        public NumberAlignment NumberAlignment { get; set; } = NumberAlignment.Right;

        // the most recent first
        public List<RecentProjectData> RecentProjects { get; set; } = [];
    }

    public class RecentProjectData
    {
        public string Path { get; set; } = string.Empty;
        public DateTime OpenedAt { get; set; }
    }
}
