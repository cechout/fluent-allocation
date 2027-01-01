using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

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

        public bool CheckUpdatesOnStartup { get; set; } = true;
        public string SkippedUpdateVersion { get; set; } = string.Empty; // e.g. "2.5.0"; empty for none

        // the templates section and the recent section of the start page, folded away
        public bool TemplatesCollapsed { get; set; }
        public bool RecentCollapsed { get; set; }

        [JsonPropertyName("ReasonsWidth")] // the name the settings file has for it
        public double? DetailsWidth { get; set; } // the width the details pane was dragged to; null for its least width
        public List<RecentProjectData> RecentProjects { get; set; } = []; // the most recent first
        public WindowData? Window { get; set; } // where the window was when it closed; null before the first close

        // the tabs open when the window closed, in their order, and which was selected
        public List<TabData> Tabs { get; set; } = [];
        public int SelectedTab { get; set; }

        public List<ProjectViewData> ProjectViews { get; set; } = []; // how each project was looked at, the most recent first
    }

    // the normal bounds of the window in physical pixels of the desktop, and whether it was maximized over them
    public class WindowData
    {
        public int Left { get; set; }
        public int Top { get; set; }
        public int Right { get; set; }
        public int Bottom { get; set; }
        public bool IsMaximized { get; set; }
    }

    public enum TabKind
    {
        Start,
        Project,
        Settings,
        Explain // the "How the Allocation Works" page
    }

    // a tab; a project tab names its file
    public class TabData
    {
        public TabKind Kind { get; set; }
        public string? Path { get; set; }
    }

    // the view of one project: the step it was on, the view of the result and each of its tables by name
    public class ProjectViewData
    {
        public string Path { get; set; } = string.Empty;
        public int Step { get; set; }
        public string? ResultView { get; set; }
        public Dictionary<string, TableViewData> Tables { get; set; } = [];
    }

    // the view of a table, its columns by title: their shares of the width, which are hidden, the sort, the grouping
    // and the groups closed
    public class TableViewData
    {
        public Dictionary<string, double> Widths { get; set; } = [];
        public List<string> Hidden { get; set; } = [];
        public string? SortColumn { get; set; } // null while unsorted
        public bool SortDescending { get; set; }
        public string? GroupColumn { get; set; }
        public List<string> Collapsed { get; set; } = [];
    }

    // a project of the recent list: its file, and when it was opened last
    public class RecentProjectData
    {
        public string Path { get; set; } = string.Empty;
        public DateTime OpenedAt { get; set; }
    }
}
