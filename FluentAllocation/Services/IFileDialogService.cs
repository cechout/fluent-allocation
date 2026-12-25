using System.Threading.Tasks;

namespace FluentAllocation.Services
{
    public enum FileKind
    {
        Workbook,
        Csv,
        Project
    }

    // the file pickers, behind an interface so the view models stay free of WinUI;
    // every method returns the chosen path, or null when the dialog was cancelled
    public interface IFileDialogService
    {
        Task<string?> PickToOpenAsync(FileKind kind);

        // the picker asks before it lets an existing file be chosen
        Task<string?> PickToSaveAsync(FileKind kind, string suggestedName);
    }
}
