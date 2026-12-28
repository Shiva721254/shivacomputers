namespace ShivaAssist.Core.Licensing;

/// <summary>Signed payload inside a Shiva Assist unlock token issued after online payment.</summary>
public sealed record UnlockTokenPayload
{
    public required string OrderId { get; init; }

    public required ServiceTier Tier { get; init; }

    public required DateTimeOffset IssuedAtUtc { get; init; }

    public required DateTimeOffset ExpiresAtUtc { get; init; }
}

/// <summary>Reason an unlock token was rejected during offline cryptographic verification.</summary>
public enum UnlockFailureReason
{
    None,
    Empty,
    Malformed,
    InvalidSignature,
    Expired,
    UnsupportedTier,
}

/// <summary>Result of validating a signed unlock token.</summary>
public sealed record UnlockValidationResult(
    bool IsValid,
    UnlockTokenPayload? Payload,
    UnlockFailureReason Failure)
{
    public static UnlockValidationResult Ok(UnlockTokenPayload payload) =>
        new(true, payload, UnlockFailureReason.None);

    public static UnlockValidationResult Fail(UnlockFailureReason reason) =>
        new(false, null, reason);
}
