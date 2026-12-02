namespace Shiva.DevOps.Application;

/// <summary>The only commands a workspace can run (P03-F03 allowlist). There is no free-form command.</summary>
public enum WorkspaceCommand
{
    Restore,
    Build,
    Test,
    Format,
}

/// <summary>Outcome of one allowlisted command. Output is truncated and is data, never instructions.</summary>
public sealed record CommandResult(WorkspaceCommand Command, int ExitCode, bool TimedOut, bool DiskLimitExceeded, string Output)
{
    public bool Succeeded => ExitCode == 0 && !TimedOut && !DiskLimitExceeded;
}

/// <summary>
/// A throw-away checkout of the exact declared baseline, detached from its origin. Disposing deletes it.
/// </summary>
public interface IExecutionWorkspace : IAsyncDisposable
{
    string Root { get; }

    ExecutionBaseline Baseline { get; }

    Task<CommandResult> RunAsync(WorkspaceCommand command, CancellationToken ct);

    /// <summary>Applies a unified diff with <c>git apply</c> (checked first, all-or-nothing). Throws <see cref="WorkspaceException"/> (patch_rejected).</summary>
    Task<IReadOnlyList<string>> ApplyPatchAsync(string patch, CancellationToken ct);

    /// <summary>Every change against the baseline (index + working tree, untracked files included) and its binary-safe patch.</summary>
    Task<(string Patch, IReadOnlyList<Shiva.DevOps.Domain.FileChange> Files)> CaptureAsync(CancellationToken ct);
}

public interface IWorkspaceFactory
{
    /// <summary>Creates the workspace or throws <see cref="WorkspaceException"/>; nothing is left behind on failure.</summary>
    Task<IExecutionWorkspace> CreateAsync(ExecutionLease lease, CancellationToken ct);
}

public sealed class WorkspaceException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
