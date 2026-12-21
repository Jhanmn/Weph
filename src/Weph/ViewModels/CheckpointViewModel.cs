using Weph.Engine.Application.Documents;
using Weph.Engine.Domain.Checkpoints;
using Weph.Formatting;

namespace Weph.ViewModels;

/// <summary>One checkpoint in the center timeline (and the right-hand details).</summary>
public sealed class CheckpointViewModel(CheckpointSummary summary, DateTimeOffset now, bool isNewest, bool isOldest)
{
    public CheckpointSummary Summary => summary;

    public CheckpointId Id => summary.Id;

    public string Message => summary.Message;

    public string Title => summary.Message.Split('\n', 2)[0].Trim();

    public string Author => summary.Author;

    public bool IsHead => summary.IsHead;

    public bool IsNewest => isNewest;

    public bool IsOldest => isOldest;

    public string ShortId => summary.Id.Short;

    public string FullId => summary.Id.ToString();

    public string RelativeTime => Format.Relative(summary.CreatedAt, now);

    public string Timestamp => Format.Timestamp(summary.CreatedAt);

    public string ContentSize => Format.Bytes(summary.ContentLength);

    public int PartCount => summary.PartCount;

    public IReadOnlyList<PartChangeViewModel> Changes { get; } = [.. summary.Changes.Select(c => new PartChangeViewModel(c))];

    public bool IsRoot => summary.ParentId is null;

    public string ChangeSummary => summary.Changes.Count switch
    {
        _ when IsRoot => $"Initial checkpoint · {summary.PartCount} parts",
        0 => "No content changes",
        1 => "1 part changed",
        var n => $"{n} parts changed",
    };

    public string Byline => $"{Author} · {RelativeTime}";

    public bool HasLongMessage => summary.Message.Contains('\n', StringComparison.Ordinal);

    public bool HasChanges => Changes.Count > 0;
}
