namespace Weph.Engine.Domain.Checkpoints;

public readonly record struct CheckpointId(Guid Value)
{
    public static CheckpointId New() => new(Guid.NewGuid());

    public static CheckpointId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse(string? value, out CheckpointId id)
    {
        var parsed = Guid.TryParse(value, out var guid);
        id = parsed ? new CheckpointId(guid) : default;
        return parsed;
    }

    /// <summary>First 8 characters, for display.</summary>
    public string Short => Value.ToString("N")[..8];

    public override string ToString() => Value.ToString("D");
}
