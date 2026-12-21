namespace Weph.ViewModels;

/// <summary>Destructive checkpoint actions wait for an inline confirmation.</summary>
public enum ConfirmationKind
{
    None,
    Restore,
    Delete,
}
