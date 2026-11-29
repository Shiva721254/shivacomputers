namespace ShivaRescue.Domain;

/// <summary>
/// One result of a diagnostic check. Evidence keeps the raw values the conclusion is based on,
/// so every line in a customer report can be traced back to a measurement.
/// </summary>
public sealed record Finding
{
    public Finding(string check, FindingStatus status, string summary, string? target = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(check);
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        Check = check;
        Status = status;
        Summary = summary;
        Target = target;
    }

    /// <summary>Stable check identifier, for example <c>storage.health</c>.</summary>
    public string Check { get; }

    public FindingStatus Status { get; }

    /// <summary>One short, human-readable sentence. Must never contain secrets.</summary>
    public string Summary { get; }

    /// <summary>The device or component the finding is about, for example <c>nvme0n1</c>.</summary>
    public string? Target { get; }

    public IReadOnlyDictionary<string, string> Evidence { get; init; } = new Dictionary<string, string>();

    public DateTimeOffset CollectedAt { get; init; } = DateTimeOffset.UtcNow;
}
