using Avalonia.Platform.Storage;
using Weph.Engine.Domain.Documents;

namespace Weph.Services;

public sealed class AvaloniaFileDialogService(TopLevelProvider topLevel) : IFileDialogService
{
    public async Task<IReadOnlyList<string>> PickDocumentsAsync()
    {
        var patterns = DocumentKinds.SupportedExtensions.Select(e => "*" + e).ToList();
        var files = await topLevel.Require().StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Track Office documents",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Office documents") { Patterns = patterns },
                new FilePickerFileType("Word") { Patterns = Patterns(DocumentKind.Word) },
                new FilePickerFileType("Excel") { Patterns = Patterns(DocumentKind.Excel) },
                new FilePickerFileType("PowerPoint") { Patterns = Patterns(DocumentKind.PowerPoint) },
            ],
        });

        return [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    public async Task<string?> PickSaveLocationAsync(string suggestedFileName, string extension)
    {
        var file = await topLevel.Require().StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export checkpoint",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = extension.TrimStart('.'),
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType(extension) { Patterns = ["*" + extension] }],
        });

        return file?.TryGetLocalPath();
    }

    private static List<string> Patterns(DocumentKind kind) =>
        [.. DocumentKinds.SupportedExtensions.Where(e => DocumentKinds.FromPath("x" + e) == kind).Select(e => "*" + e)];
}
