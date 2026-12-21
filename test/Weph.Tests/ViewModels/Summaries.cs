using Weph.Engine.Application.Documents;
using Weph.Engine.Domain.Checkpoints;
using Weph.Engine.Domain.Documents;
using Weph.Engine.Domain.Packages;

namespace Weph.Tests.ViewModels;

/// <summary>Builders for engine DTOs used by view-model tests.</summary>
internal static class Summaries
{
    public static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    public static CheckpointSummary Checkpoint(
        string message = "Checkpoint",
        bool isHead = false,
        CheckpointId? parent = null,
        bool root = false,
        params PartChange[] changes) =>
        new(
            CheckpointId.New(),
            root ? null : parent ?? CheckpointId.New(),
            message,
            "ada",
            Now.AddMinutes(-5),
            isHead,
            2048,
            6,
            changes);

    public static DocumentOverview Overview(
        string path,
        WorkingState state,
        IReadOnlyList<CheckpointSummary>? checkpoints = null,
        IReadOnlyList<PartChange>? pending = null) =>
        new(
            path,
            DocumentKinds.FromPath(path),
            state,
            4096,
            Now,
            1000,
            2000,
            7,
            checkpoints ?? [],
            pending ?? []);

    public static PartChange Modified(string path = "word/document.xml") => new(path, PartChangeKind.Modified, 100, 120);
}
