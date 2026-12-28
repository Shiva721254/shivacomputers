namespace ShivaAssist.Core.Licensing;

/// <summary>Service tier required to run a repair operation. Undo operations are always <see cref="Free"/>.</summary>
public enum ServiceTier
{
    Free,
    Recovery,
}
