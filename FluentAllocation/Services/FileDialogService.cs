using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.Windows.Storage.Pickers;

namespace FluentAllocation.Services
{
    // the Windows App SDK pickers, which take the window id directly and so work in an unpackaged app;
    // every one starts in Documents, as version 1 did
    public sealed class FileDialogService : IFileDialogService
    {
        private readonly WindowId _windowId;

        public FileDialogService(WindowId windowId)
        {
            _windowId = windowId;
        }

        public async Task<string?> PickToOpenAsync(FileKind kind)
        {
            var picker = new FileOpenPicker(_windowId)
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };
            picker.FileTypeFilter.Add(Extension(kind));

            PickFileResult? result = await picker.PickSingleFileAsync();
            return result?.Path;
        }

        public async Task<string?> PickToSaveAsync(FileKind kind, string suggestedName)
        {
            var picker = new FileSavePicker(_windowId)
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = suggestedName,
                DefaultFileExtension = Extension(kind)
            };
            picker.FileTypeChoices.Add(TypeName(kind), new List<string> { Extension(kind) });

            PickFileResult? result = await picker.PickSaveFileAsync();
            return result?.Path;
        }

        private static string Extension(FileKind kind) => kind switch
        {
            FileKind.Workbook => ".xlsx",
            FileKind.Csv => ".csv",
            _ => ".allocation"
        };

        private static string TypeName(FileKind kind) => kind switch
        {
            FileKind.Workbook => "Excel Workbook",
            FileKind.Csv => "CSV File",
            _ => "Fluent Allocation Project"
        };
    }
}
