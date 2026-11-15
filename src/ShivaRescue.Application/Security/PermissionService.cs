using ShivaRescue.Domain;

namespace ShivaRescue.Application.Security;

/// <summary>
/// Holds the repair job that commands and workflow steps currently run for. Set once per job by the host.
/// </summary>
public sealed class ExecutionScope
{
    public RepairJob? Job { get; private set; }

    public void Begin(RepairJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        Job = job;
    }
}

/// <summary>What the permission service needs to know about the tool being run.</summary>
public sealed record ToolPermissionProfile(string ToolId, SafetyClass SafetyClass, bool MetadataOnly);

/// <summary>
/// The shared authorization policy (architecture specification, section 4.3). Every command and every
/// workflow step passes through here. Read-only work needs job consent; anything that writes needs an
/// approved planned action that targets exactly this device.
/// </summary>
public sealed class PermissionService(ExecutionScope scope, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public ExecutionScope Scope => scope;

    public PolicyDecision Authorize(ToolPermissionProfile tool, SafetyClass requested, string? target, string? actionId)
    {
        ArgumentNullException.ThrowIfNull(tool);

        // The manifest's classification wins: a caller can never declare a writing tool as read-only.
        var effective = (SafetyClass)Math.Max((int)tool.SafetyClass, (int)requested);
        var job = scope.Job;
        var now = _time.GetUtcNow();

        if (job is null)
        {
            return effective == SafetyClass.Read && tool.MetadataOnly
                ? PolicyDecision.Allow("Device metadata only; no job required.")
                : PolicyDecision.Deny($"'{tool.ToolId}' reads or changes customer data and needs an active repair job with consent.");
        }

        if (effective == SafetyClass.Read)
        {
            return job.HasValidConsent(ConsentScope.Diagnose, now)
                ? PolicyDecision.Allow("Read-only command covered by job consent.")
                : PolicyDecision.Deny("No valid customer consent for this job.");
        }

        if (actionId is null)
        {
            return PolicyDecision.Deny($"'{tool.ToolId}' is class {effective} and must belong to an approved planned action.");
        }

        var action = job.Actions.FirstOrDefault(a => a.Id == actionId);
        if (action is null)
        {
            return PolicyDecision.Deny($"Action '{actionId}' is not planned for job {job.Number}.");
        }

        if (action.SafetyClass < effective)
        {
            return PolicyDecision.Deny($"Action '{actionId}' was approved as class {action.SafetyClass}, but this command is class {effective}.");
        }

        if (target is not null && !string.Equals(action.Target, target, StringComparison.Ordinal))
        {
            return PolicyDecision.Deny($"Command target {target} is outside the approved scope ({action.Target}).");
        }

        return ApprovalPolicy.Evaluate(job, action, now);
    }
}
