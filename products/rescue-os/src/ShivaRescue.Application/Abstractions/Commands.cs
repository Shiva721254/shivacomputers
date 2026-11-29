using ShivaRescue.Domain;

namespace ShivaRescue.Application.Abstractions;

public enum ArgumentKind
{
    /// <summary>A fixed switch such as <c>--json=c</c>. Must be listed in the tool manifest.</summary>
    Flag,

    /// <summary>A fixed value such as an output column list. Must be listed in the tool manifest.</summary>
    Literal,

    /// <summary>A device path. Must match the tool's device pattern and the request's target.</summary>
    Device,
}

/// <summary>A typed command-line argument. Free text never reaches a process.</summary>
public sealed record CommandArgument(ArgumentKind Kind, string Value)
{
    public static CommandArgument Flag(string value) => new(ArgumentKind.Flag, value);

    public static CommandArgument Literal(string value) => new(ArgumentKind.Literal, value);

    public static CommandArgument Device(string path) => new(ArgumentKind.Device, path);

    public override string ToString() => Value;
}

/// <summary>
/// A request to run an approved tool. The tool is referenced by its manifest ID, never by path.
/// </summary>
public sealed record CommandRequest(string OperationId, string ToolId, IReadOnlyList<CommandArgument> Arguments)
{
    /// <summary>The safety class the caller expects. The manifest's class wins if it is higher.</summary>
    public SafetyClass SafetyClass { get; init; } = SafetyClass.Read;

    /// <summary>The device this command is scoped to. Every Device argument must equal it.</summary>
    public string? Target { get; init; }

    /// <summary>For C/W/D commands: the planned, approved action this command belongs to.</summary>
    public string? ActionId { get; init; }

    /// <summary>Requested time limit; capped at the manifest's maximum.</summary>
    public TimeSpan? Timeout { get; init; }
}

public enum CommandOutcome
{
    /// <summary>The process ran to completion. Check <see cref="CommandResult.ExitCode"/>.</summary>
    Completed,

    /// <summary>Refused by the manifest, the argument validation or the permission policy.</summary>
    Denied,

    /// <summary>The tool is not installed on this host.</summary>
    Unavailable,

    /// <summary>The tool is not defined for this platform.</summary>
    Unsupported,

    /// <summary>The process could not be started.</summary>
    Failed,

    TimedOut,

    Cancelled,
}

public sealed record CommandResult(
    string OperationId,
    CommandOutcome Outcome,
    int? ExitCode,
    string StandardOutput,
    string StandardError,
    TimeSpan Duration)
{
    /// <summary>Why the command was denied or did not run.</summary>
    public string? Message { get; init; }

    public static CommandResult NotRun(string operationId, CommandOutcome outcome, string message) =>
        new(operationId, outcome, null, string.Empty, string.Empty, TimeSpan.Zero) { Message = message };
}

/// <summary>
/// The single way the application runs external tools (architecture specification, section 6).
/// Implementations validate the request against the tool manifest, check permissions, run without a shell,
/// enforce the time limit, write a redacted audit record and return a standard result.
/// </summary>
public interface ICommandExecutor
{
    Task<CommandResult> ExecuteAsync(CommandRequest request, CancellationToken cancellationToken);
}
