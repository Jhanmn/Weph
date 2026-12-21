namespace Weph.Engine.Application.Ports;

/// <summary>Tells whether another application currently has a document open.</summary>
public interface IOpenDocumentDetector
{
    /// <returns>A display name of the application (e.g. "WPS Office"), or <c>null</c>.</returns>
    string? FindEditor(string documentPath);
}
