namespace ShivaRescue.Domain;

/// <summary>Customer consent for one scope of work, with optional expiry and revocation.</summary>
public sealed record ConsentRecord(
    ConsentScope Scope,
    string GrantedBy,
    string Method,
    DateTimeOffset GrantedAt,
    DateTimeOffset? ExpiresAt = null)
{
    public DateTimeOffset? RevokedAt { get; init; }

    public bool IsValidAt(DateTimeOffset moment) =>
        moment >= GrantedAt
        && (ExpiresAt is null || moment < ExpiresAt)
        && (RevokedAt is null || moment < RevokedAt);
}

/// <summary>An action the technician proposes. Its safety class decides which approval it needs.</summary>
public sealed record PlannedAction(
    string Id,
    string Type,
    SafetyClass SafetyClass,
    string Target,
    string Description)
{
    /// <summary>Hashed serial number of the target disk. Required for destructive actions.</summary>
    public string? TargetSerialHash { get; init; }

    /// <summary>For copy-out actions: the destination is confirmed to be encrypted technician storage.</summary>
    public bool DestinationEncrypted { get; init; }
}

/// <summary>Customer approval for one specific action.</summary>
public sealed record Approval(
    string ActionId,
    string ApprovedBy,
    string Method,
    DateTimeOffset ApprovedAt)
{
    /// <summary>Destructive actions: the technician confirmed the target model and serial on screen a second time.</summary>
    public bool SecondConfirmation { get; init; }

    /// <summary>Destructive actions: serial hash shown during the second confirmation.</summary>
    public string? ConfirmedSerialHash { get; init; }

    /// <summary>Destructive actions: a verified backup exists, or the customer signed a waiver.</summary>
    public bool BackupVerifiedOrWaived { get; init; }
}
