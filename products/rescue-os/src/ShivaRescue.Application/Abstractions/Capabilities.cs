namespace ShivaRescue.Application.Abstractions;

/// <summary>Whether an adapter could deliver a capability on this host.</summary>
public enum CapabilityStatus
{
    Supported,

    /// <summary>This host or adapter cannot do this at all.</summary>
    Unsupported,

    /// <summary>Normally possible, but a tool, driver or permission is missing now.</summary>
    Unavailable,

    /// <summary>Refused by policy or the tool manifest.</summary>
    Denied,
}

/// <summary>
/// Result of a capability call. Adapters return Unsupported or Unavailable explicitly instead of
/// silently falling back to another, possibly unsafe, method.
/// </summary>
public sealed record CapabilityResult<T>(CapabilityStatus Status, T? Value, string? Reason)
{
    public bool IsSupported => Status == CapabilityStatus.Supported && Value is not null;
}

/// <summary>Factory methods for <see cref="CapabilityResult{T}"/>.</summary>
public static class Capability
{
    public static CapabilityResult<T> Ok<T>(T value) => new(CapabilityStatus.Supported, value, null);

    public static CapabilityResult<T> Unsupported<T>(string reason) => new(CapabilityStatus.Unsupported, default, reason);

    public static CapabilityResult<T> Unavailable<T>(string reason) => new(CapabilityStatus.Unavailable, default, reason);

    public static CapabilityResult<T> Denied<T>(string reason) => new(CapabilityStatus.Denied, default, reason);
}
