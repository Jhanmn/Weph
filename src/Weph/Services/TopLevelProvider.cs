using Avalonia.Controls;

namespace Weph.Services;

/// <summary>Hands platform services the window they should attach dialogs to.</summary>
public sealed class TopLevelProvider
{
    public TopLevel? TopLevel { get; set; }

    public TopLevel Require() => TopLevel ?? throw new InvalidOperationException("The main window is not open yet.");
}
