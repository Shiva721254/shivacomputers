namespace ShivaRescue.Domain;

/// <summary>Result of checking whether an action may run.</summary>
public sealed record PolicyDecision(bool Allowed, string Reason)
{
    public static PolicyDecision Allow(string reason) => new(true, reason);

    public static PolicyDecision Deny(string reason) => new(false, reason);
}

/// <summary>
/// Approval rules per safety class (development plan, section 8). This is the single place that decides
/// whether an action may touch a customer device; the privileged helper must call it before every operation.
/// </summary>
public static class ApprovalPolicy
{
    public static PolicyDecision Evaluate(RepairJob job, PlannedAction action, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(action);

        if (!job.HasValidConsent(ConsentScope.Diagnose, now))
        {
            return PolicyDecision.Deny("No valid job consent recorded at intake.");
        }

        return action.SafetyClass switch
        {
            SafetyClass.Read => PolicyDecision.Allow("Read-only action covered by job consent."),
            SafetyClass.CopyOut => EvaluateCopyOut(job, action, now),
            SafetyClass.Write => EvaluateWrite(job, action, now),
            SafetyClass.Destructive => EvaluateDestructive(job, action, now),
            _ => PolicyDecision.Deny("Unknown safety class."),
        };
    }

    private static PolicyDecision EvaluateCopyOut(RepairJob job, PlannedAction action, DateTimeOffset now)
    {
        if (!job.HasValidConsent(ConsentScope.CopyData, now))
        {
            return PolicyDecision.Deny("Customer has not consented to copying their data.");
        }

        return action.DestinationEncrypted
            ? PolicyDecision.Allow("Copy consent recorded and destination is encrypted.")
            : PolicyDecision.Deny("Copy destination is not confirmed as encrypted technician storage.");
    }

    private static PolicyDecision EvaluateWrite(RepairJob job, PlannedAction action, DateTimeOffset now)
    {
        return job.FindApproval(action.Id, now) is not null
            ? PolicyDecision.Allow("Customer approved this action.")
            : PolicyDecision.Deny("This action changes the device and needs the customer's approval.");
    }

    private static PolicyDecision EvaluateDestructive(RepairJob job, PlannedAction action, DateTimeOffset now)
    {
        var approval = job.FindApproval(action.Id, now);
        if (approval is null)
        {
            return PolicyDecision.Deny("Destructive action needs the customer's written approval.");
        }

        if (!approval.BackupVerifiedOrWaived)
        {
            return PolicyDecision.Deny("Destructive action needs a verified backup or a signed waiver.");
        }

        if (!approval.SecondConfirmation)
        {
            return PolicyDecision.Deny("Destructive action needs a second on-screen confirmation.");
        }

        if (action.TargetSerialHash is null
            || !string.Equals(action.TargetSerialHash, approval.ConfirmedSerialHash, StringComparison.Ordinal))
        {
            return PolicyDecision.Deny("Confirmed disk does not match the action's target disk.");
        }

        return PolicyDecision.Allow("Approval, backup and second confirmation recorded for this disk.");
    }
}
