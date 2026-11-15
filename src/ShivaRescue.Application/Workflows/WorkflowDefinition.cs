using ShivaRescue.Domain;

namespace ShivaRescue.Application.Workflows;

public enum FailureMode
{
    /// <summary>Stop the workflow (default).</summary>
    Stop,

    /// <summary>Record the result and continue with the next step (used by diagnostics).</summary>
    Continue,

    /// <summary>Stop and send the technician to another workflow, such as safe imaging.</summary>
    Route,
}

/// <summary>What happens when a step does not succeed or reports a critical finding.</summary>
public sealed record FailureBehavior(FailureMode Mode, string? RouteTo = null)
{
    public static readonly FailureBehavior Stop = new(FailureMode.Stop);
    public static readonly FailureBehavior Continue = new(FailureMode.Continue);

    public static FailureBehavior RouteToWorkflow(string workflowId) => new(FailureMode.Route, workflowId);

    public override string ToString() => Mode switch
    {
        FailureMode.Route => "route:" + RouteTo,
        _ => Mode.ToString().ToLowerInvariant(),
    };
}

/// <summary>One step: a reference to an approved action, never a command.</summary>
public sealed record WorkflowStep(string Id, string Action)
{
    public FailureBehavior OnFailure { get; init; } = FailureBehavior.Stop;

    /// <summary>Step IDs that must have succeeded before this step may run.</summary>
    public IReadOnlyList<string> Requires { get; init; } = [];

    /// <summary>Optional override of the action's default time limit.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>A versioned repair or diagnostic sequence, loaded from JSON (schema <c>shiva.rescue.workflow/1.0</c>).</summary>
public sealed record WorkflowDefinition(string WorkflowId, string Name, string Version, IReadOnlyList<WorkflowStep> Steps)
{
    public const string Schema = "shiva.rescue.workflow/1.0";

    public string? Description { get; init; }

    /// <summary>Consent the customer must have given before the first step runs.</summary>
    public IReadOnlyList<ConsentScope> RequiresConsent { get; init; } = [ConsentScope.Diagnose];
}
