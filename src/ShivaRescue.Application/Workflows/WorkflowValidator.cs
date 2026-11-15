using System.Text.RegularExpressions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Workflows;

public sealed record WorkflowValidation(IReadOnlyList<string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// Checks a workflow against the action catalog and the safety rules before anything runs
/// (architecture specification, section 8.2).
/// </summary>
public static partial class WorkflowValidator
{
    public static readonly TimeSpan MaxStepTimeout = TimeSpan.FromHours(24);

    public static WorkflowValidation Validate(WorkflowDefinition workflow, ActionRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(registry);
        var errors = new List<string>();

        if (!IdPattern().IsMatch(workflow.WorkflowId))
        {
            errors.Add($"workflowId '{workflow.WorkflowId}' must use lowercase letters, digits and hyphens.");
        }

        if (!VersionPattern().IsMatch(workflow.Version))
        {
            errors.Add($"version '{workflow.Version}' must look like 1.0 or 1.0.0.");
        }

        if (!workflow.RequiresConsent.Contains(ConsentScope.Diagnose))
        {
            errors.Add("requiresConsent must include Diagnose: every workflow reads from a customer device.");
        }

        if (workflow.Steps.Count == 0)
        {
            errors.Add("A workflow needs at least one step.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var approvalGateSeen = false;

        foreach (var step in workflow.Steps)
        {
            var where = $"Step '{step.Id}'";
            if (!seen.Add(step.Id))
            {
                errors.Add($"{where}: duplicate step id; give repeated actions an explicit id.");
            }

            var descriptor = ActionCatalog.Find(step.Action);
            if (descriptor is null)
            {
                errors.Add($"{where}: unknown action '{step.Action}'.");
                continue;
            }

            if (registry.Find(step.Action) is null)
            {
                errors.Add($"{where}: action '{step.Action}' is not available in this build (planned for {descriptor.PlannedRelease}).");
            }

            foreach (var required in step.Requires.Where(r => !seen.Contains(r) || r == step.Id))
            {
                errors.Add($"{where}: requires '{required}', which is not an earlier step.");
            }

            if (step.Timeout is { } timeout && (timeout <= TimeSpan.Zero || timeout > MaxStepTimeout))
            {
                errors.Add($"{where}: timeout must be between 1 second and {MaxStepTimeout.TotalHours:0} hours.");
            }

            if (step.OnFailure.Mode == FailureMode.Route && (step.OnFailure.RouteTo is null || !IdPattern().IsMatch(step.OnFailure.RouteTo)))
            {
                errors.Add($"{where}: route target '{step.OnFailure.RouteTo}' is not a valid workflow id.");
            }

            if (step.OnFailure.Mode == FailureMode.Route && step.OnFailure.RouteTo == workflow.WorkflowId)
            {
                errors.Add($"{where}: a workflow cannot route to itself.");
            }

            if (step.Action == "RequestRepairApproval")
            {
                approvalGateSeen = true;
            }

            if (descriptor.SafetyClass > SafetyClass.Read && !approvalGateSeen)
            {
                errors.Add($"{where}: '{step.Action}' is class {descriptor.SafetyClass} and must come after a RequestRepairApproval step.");
            }

            if (descriptor.SafetyClass == SafetyClass.CopyOut && !workflow.RequiresConsent.Contains(ConsentScope.CopyData))
            {
                errors.Add($"{where}: '{step.Action}' copies customer data, so requiresConsent must include CopyData.");
            }

            if (descriptor.SafetyClass > SafetyClass.Read && step.OnFailure.Mode == FailureMode.Continue)
            {
                errors.Add($"{where}: a step that changes data may not continue after a failure.");
            }
        }

        return new WorkflowValidation(errors);
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^\d+\.\d+(\.\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
