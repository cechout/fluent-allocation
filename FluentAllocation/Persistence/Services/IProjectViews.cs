using FluentAllocation.Persistence.Models;

namespace FluentAllocation.Persistence.Services
{
    // how each project was looked at, kept by its path; behind an interface so the view models and their tests need no
    // settings file
    public interface IProjectViews
    {
        // null for a project not looked at before
        ProjectViewData? ViewOf(string path);

        // keeps the view and moves it to the top; the oldest go once there are too many
        void SaveView(ProjectViewData view);

        // the project was renamed, so its view follows it to the new path
        void MoveView(string oldPath, string newPath);
    }
}
