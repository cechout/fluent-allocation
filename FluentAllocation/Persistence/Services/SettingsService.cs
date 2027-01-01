using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.Persistence.Models;

namespace FluentAllocation.Persistence.Services
{
    // the live settings:
    // every setter saves and raises its own event; MainWindow applies the theme
    public class SettingsService : IRecentProjects, IProjectViews
    {
        // === singleton instance ===

        public static SettingsService Instance { get; } = new SettingsService();


        // === fields ===

        private const int RecentProjectLimit = 10;
        private const int ProjectViewLimit = 30; // more than the recent list, so a project opened from elsewhere keeps its view a while

        private AppTheme _appTheme = AppTheme.System;
        private NumberAlignment _numberAlignment = NumberAlignment.Right;
        private bool _checkUpdatesOnStartup = true;
        private string _skippedUpdateVersion = string.Empty;
        private bool _templatesCollapsed;
        private bool _recentCollapsed;
        private double? _detailsWidth;
        private List<RecentProjectData> _recentProjects = [];
        private WindowData? _window;
        private List<TabData> _tabs = [];
        private int _selectedTab;
        private List<ProjectViewData> _projectViews = [];


        // === events ===

        public event Action<AppTheme>? ThemeChanged;

        public event Action? NumberAlignmentChanged;


        // === settings ===

        public AppTheme AppTheme
        {
            get => _appTheme;
            set
            {
                if (_appTheme == value) return;

                _appTheme = value;
                Save();
                ThemeChanged?.Invoke(value);
            }
        }

        public NumberAlignment NumberAlignment
        {
            get => _numberAlignment;
            set
            {
                if (_numberAlignment == value) return;

                _numberAlignment = value;
                Save();
                NumberAlignmentChanged?.Invoke();
            }
        }

        // whether the app asks for a newer version once per start
        public bool CheckUpdatesOnStartup
        {
            get => _checkUpdatesOnStartup;
            set
            {
                if (_checkUpdatesOnStartup == value) return;

                _checkUpdatesOnStartup = value;
                Save();
            }
        }

        // the version "Skip this version" was ticked for; empty for none
        public string SkippedUpdateVersion
        {
            get => _skippedUpdateVersion;
            set
            {
                if (_skippedUpdateVersion == value) return;

                _skippedUpdateVersion = value;
                Save();
            }
        }

        public double? DetailsWidth
        {
            get => _detailsWidth;
            set
            {
                if (_detailsWidth == value) return;

                _detailsWidth = value;
                Save();
            }
        }

        public bool TemplatesCollapsed
        {
            get => _templatesCollapsed;
            set
            {
                if (_templatesCollapsed == value) return;

                _templatesCollapsed = value;
                Save();
            }
        }

        public bool RecentCollapsed
        {
            get => _recentCollapsed;
            set
            {
                if (_recentCollapsed == value) return;

                _recentCollapsed = value;
                Save();
            }
        }


        // === recent projects ===

        public IReadOnlyList<RecentProjectData> RecentProjects => _recentProjects;

        // moves the path to the top, or adds it there
        public void AddRecent(string path, DateTime openedAt)
        {
            _recentProjects.RemoveAll(item => SamePath(item.Path, path));
            _recentProjects.Insert(0, new RecentProjectData { Path = path, OpenedAt = openedAt });
            if (_recentProjects.Count > RecentProjectLimit) _recentProjects.RemoveRange(RecentProjectLimit, _recentProjects.Count - RecentProjectLimit);
            Save();
        }

        public void RemoveRecent(string path)
        {
            if (_recentProjects.RemoveAll(item => SamePath(item.Path, path)) > 0) Save();
        }


        // === window and tabs ===

        public WindowData? Window => _window;

        public IReadOnlyList<TabData> Tabs => _tabs;

        public int SelectedTab => _selectedTab;

        // written when the window closes
        public void SaveWindow(WindowData window)
        {
            _window = window;
            Save();
        }

        // written whenever the tabs change, so a crash keeps them too
        public void SaveTabs(IEnumerable<TabData> tabs, int selected)
        {
            _tabs = [.. tabs];
            _selectedTab = selected;
            Save();
        }


        // === project views ===

        public ProjectViewData? ViewOf(string path) => _projectViews.FirstOrDefault(view => SamePath(view.Path, path));

        public void SaveView(ProjectViewData view)
        {
            _projectViews.RemoveAll(other => SamePath(other.Path, view.Path));
            _projectViews.Insert(0, view);
            if (_projectViews.Count > ProjectViewLimit) _projectViews.RemoveRange(ProjectViewLimit, _projectViews.Count - ProjectViewLimit);
            Save();
        }

        public void MoveView(string oldPath, string newPath)
        {
            if (ViewOf(oldPath) is not ProjectViewData view) return;
            view.Path = newPath;
            SaveView(view);
        }

        private static bool SamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);


        // === load and save ===

        // takes over the settings of a file:
        // - an unknown theme or alignment falls back to the default
        // - a tab of an unknown kind, a recent project and a project view without a path are left out
        // - the recent projects and the project views are cut to their limits
        public void LoadFromData(AppSettingsData data)
        {
            _appTheme = Enum.IsDefined(data.AppTheme) ? data.AppTheme : AppTheme.System;
            _numberAlignment = Enum.IsDefined(data.NumberAlignment) ? data.NumberAlignment : NumberAlignment.Right;
            _checkUpdatesOnStartup = data.CheckUpdatesOnStartup;
            _skippedUpdateVersion = data.SkippedUpdateVersion ?? string.Empty;
            _templatesCollapsed = data.TemplatesCollapsed;
            _recentCollapsed = data.RecentCollapsed;
            _detailsWidth = data.DetailsWidth;
            _recentProjects = data.RecentProjects.Where(item => !string.IsNullOrWhiteSpace(item.Path)).Take(RecentProjectLimit).ToList();
            _window = data.Window;
            _tabs = data.Tabs.Where(tab => Enum.IsDefined(tab.Kind)).ToList();
            _selectedTab = data.SelectedTab;
            _projectViews = data.ProjectViews.Where(view => !string.IsNullOrWhiteSpace(view.Path)).Take(ProjectViewLimit).ToList();
        }

        public AppSettingsData ToData() => new AppSettingsData
        {
            AppTheme = _appTheme,
            NumberAlignment = _numberAlignment,
            CheckUpdatesOnStartup = _checkUpdatesOnStartup,
            SkippedUpdateVersion = _skippedUpdateVersion,
            TemplatesCollapsed = _templatesCollapsed,
            RecentCollapsed = _recentCollapsed,
            DetailsWidth = _detailsWidth,
            RecentProjects = _recentProjects.ToList(),
            Window = _window,
            Tabs = _tabs.ToList(),
            SelectedTab = _selectedTab,
            ProjectViews = _projectViews.ToList()
        };

        private void Save() => PersistenceService.Instance.SaveSettings(ToData());
    }
}
