namespace ShivaRescue.Domain;

/// <summary>Outcome of any operation: a command, an adapter call or a workflow step.</summary>
public enum OperationOutcome
{
    /// <summary>Completed as intended.</summary>
    Succeeded,

    /// <summary>Ran but did not complete as intended.</summary>
    Failed,

    /// <summary>This host or adapter cannot perform the operation at all (for example, a Linux-only check on Windows).</summary>
    Unsupported,

    /// <summary>Supported, but a tool, driver or permission is missing right now.</summary>
    Unavailable,

    /// <summary>Refused by the authorization policy or the tool manifest.</summary>
    Denied,

    /// <summary>Waiting for something a person must provide: consent, approval or a recovery key.</summary>
    Blocked,

    /// <summary>Stopped at its time limit.</summary>
    TimedOut,

    /// <summary>Cancelled by the technician.</summary>
    Cancelled,
}

/// <summary>A next step for the technician, with the safety class of that step.</summary>
public sealed record Remediation(string Id, SafetyClass SafetyClass, string Text, string? Target = null);

/// <summary>
/// The standard result shape used across the whole application (architecture specification, section 6.3):
/// operation identifier, outcome, exit code, structured findings and remediation guidance.
/// <see cref="Detail"/> carries a short reason for non-successful outcomes.
/// </summary>
public sealed record OperationResult(
    string OperationId,
    OperationOutcome Outcome,
    int? ExitCode,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<Remediation> Remediation)
{
    public string? Detail { get; init; }

    public bool Succeeded => Outcome == OperationOutcome.Succeeded;

    public static OperationResult Success(string operationId, IReadOnlyList<Finding> findings, IReadOnlyList<Remediation>? remediation = null) =>
        new(operationId, OperationOutcome.Succeeded, null, findings, remediation ?? []);

    public static OperationResult Of(string operationId, OperationOutcome outcome, string detail) =>
        new(operationId, outcome, null, [], []) { Detail = detail };
}
