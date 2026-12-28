using ShivaAssist.Core.Repairs;

namespace ShivaAssist.Core.Licensing;

/// <summary>Determines which repair operations are currently unlocked for this session.</summary>
public interface IServiceEntitlement
{
    bool IsTechnicianMode { get; }

    ServiceTier ActiveTier { get; }

    UnlockTokenPayload? ActivePayload { get; }

    bool IsUnlocked(RepairOperation operation);

    UnlockValidationResult TryActivate(string? token);
}
