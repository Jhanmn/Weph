namespace Weph.ViewModels;

public enum NotificationKind
{
    Success,
    Error,
}

public sealed record Notification(string Message, NotificationKind Kind)
{
    public bool IsError => Kind == NotificationKind.Error;
}
