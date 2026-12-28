using System;
using System.Collections.Generic;
using System.Linq;
using FluentAllocation.Persistence.Models;

namespace FluentAllocation.Persistence.Services
{
    // the live settings:
    // every setter saves and raises its own event; MainWindow applies the theme
    public class SettingsService : IRecentProjects
    {
        // === singleton instance ===

        public static SettingsService Instance { get; } = new SettingsService();


        // === fields ===

        private const int RecentProjectLimit = 10;

        private AppTheme _appTheme = AppTheme.System;
        private NumberAlignment _numberAlignment = NumberAlignment.Right;
        private List<RecentProjectData> _recentProjects = [];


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


        // === recent projects ===

        public IReadOnlyList<RecentProjectData> RecentProjects => _recentProjects;

        // moves the path to the top, or adds it there
        public void AddRecent(string path, DateTime openedAt)
        {
            _recentProjects.RemoveAll(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
            _recentProjects.Insert(0, new RecentProjectData { Path = path, OpenedAt = openedAt });
            if (_recentProjects.Count > RecentProjectLimit) _recentProjects.RemoveRange(RecentProjectLimit, _recentProjects.Count - RecentProjectLimit);
            Save();
        }

        public void RemoveRecent(string path)
        {
            if (_recentProjects.RemoveAll(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)) > 0) Save();
        }


        // === load and save ===

        // an unknown theme or alignment in the file falls back to the default
        public void LoadFromData(AppSettingsData data)
        {
            _appTheme = Enum.IsDefined(data.AppTheme) ? data.AppTheme : AppTheme.System;
            _numberAlignment = Enum.IsDefined(data.NumberAlignment) ? data.NumberAlignment : NumberAlignment.Right;
            _recentProjects = data.RecentProjects.Where(item => !string.IsNullOrWhiteSpace(item.Path)).Take(RecentProjectLimit).ToList();
        }

        public AppSettingsData ToData() => new AppSettingsData { AppTheme = _appTheme, NumberAlignment = _numberAlignment, RecentProjects = _recentProjects.ToList() };

        private void Save() => PersistenceService.Instance.SaveSettings(ToData());
    }
}
