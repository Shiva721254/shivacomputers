using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Modules.Repair;

/// <summary>
/// Approval gate. Every later step that copies or changes data must be a planned action for this job,
/// with the customer's approval recorded, before the workflow may continue.
/// </summary>
public sealed class RequestRepairApprovalAction : IWorkflowAction
{
    public string Id => "RequestRepairApproval";

    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(10);

    public Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var now = context.Time.GetUtcNow();
        var missing = new List<string>();

        foreach (var step in context.Workflow.Steps.Skip(context.CurrentStepIndex + 1))
        {
            var descriptor = ActionCatalog.Find(step.Action);
            if (descriptor is null || descriptor.SafetyClass == SafetyClass.Read)
            {
                continue;
            }

            var planned = context.Job.Actions.FirstOrDefault(a => a.Id == step.Id);
            var decision = planned is null
                ? PolicyDecision.Deny("not planned")
                : ApprovalPolicy.Evaluate(context.Job, planned, now);
            if (!decision.Allowed)
            {
                missing.Add($"{step.Id} ({decision.Reason})");
            }
        }

        return Task.FromResult(missing.Count == 0
            ? OperationResult.Success(Id, [])
            : OperationResult.Of(Id, OperationOutcome.Blocked, "Waiting for customer approval: " + string.Join("; ", missing)));
    }
}
