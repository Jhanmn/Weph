namespace Weph.Services;

/// <summary>Native open/save dialogs, abstracted so view models stay testable.</summary>
public interface IFileDialogService
{
    /// <summary>Lets the user pick Office documents. Returns local paths; empty when cancelled.</summary>
    Task<IReadOnlyList<string>> PickDocumentsAsync();

    /// <summary>Asks where to save a copy. Returns <c>null</c> when cancelled.</summary>
    Task<string?> PickSaveLocationAsync(string suggestedFileName, string extension);
}
