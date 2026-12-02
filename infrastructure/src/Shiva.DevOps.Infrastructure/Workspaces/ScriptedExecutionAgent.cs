using Microsoft.Extensions.Configuration;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure.Workspaces;

public sealed class ScriptedAgentOptions
{
    /// <summary>Folder with operator-prepared patches, one per task: <c>{taskId:N}.patch</c>.</summary>
    public string ScriptRoot { get; set; } = Path.Combine(Path.GetTempPath(), "sdm-scripts");

    public WorkspaceCommand[] Commands { get; set; } = [WorkspaceCommand.Restore, WorkspaceCommand.Build, WorkspaceCommand.Test];

    public const int MaxPatchBytes = 1_048_576;

    public static ScriptedAgentOptions From(IConfiguration c) => new() { ScriptRoot = c["Agent:ScriptRoot"] ?? new ScriptedAgentOptions().ScriptRoot };
}

/// <summary>
/// SDM-P03-F04 deterministic agent. No AI and no network: in a fresh isolated workspace it applies the prepared patch
/// for the task (LocalImplement only), then runs the allowlisted commands. The patch is data; it is never executed.
/// Any failure ends the execution as Failed; nothing leaves the workspace in this step (F05 records the candidate).
/// </summary>
public sealed class ScriptedExecutionAgent(IWorkspaceFactory workspaces, ScriptedAgentOptions options, IPreparedPatches? uploaded = null) : IExecutionAgent
{
    public async Task<AgentResult> RunAsync(ExecutionLease lease, CancellationToken ct)
    {
        var patch = lease.Operation == GovernanceOperation.LocalImplement ? await ReadPatchAsync(lease.TaskId, ct) : null;
        if (lease.Operation == GovernanceOperation.LocalImplement && patch is null)
        {
            return new AgentResult(false, "No prepared patch for this task.");
        }

        try
        {
            await using var ws = await workspaces.CreateAsync(lease, ct);
            var steps = new List<string>();
            if (patch is not null)
            {
                steps.Add($"patch applied ({(await ws.ApplyPatchAsync(patch, ct)).Count} files)");
            }

            var checks = new List<CheckResult>();
            var result = await RunCommandsAsync(ws, steps, checks, ct);
            var tests = await ws.CollectTestReportAsync(ct);   // P04-T00: also on failure, and removed before capture
            if (!result.CandidateReady)
            {
                return tests is { Failed: > 0 } t ? result with { Summary = $"{result.Summary}; failing: {string.Join(", ", t.FailingTests.Take(5))}" } : result;
            }

            var (diff, files) = await ws.CaptureAsync(ct);   // F05: captured before the workspace is deleted
            return result with { Candidate = new CandidateCapture(diff, files, checks, tests) };
        }
        catch (WorkspaceException ex)
        {
            return new AgentResult(false, $"Workspace refused: {ex.Code}");
        }
    }

    private async Task<AgentResult> RunCommandsAsync(IExecutionWorkspace ws, List<string> steps, List<CheckResult> checks, CancellationToken ct)
    {
        foreach (var command in options.Commands)
        {
            var r = await ws.RunAsync(command, ct);
            var verdict = r.TimedOut ? "timed out" : r.DiskLimitExceeded ? "disk limit" : r.ExitCode == 0 ? "ok" : $"exit {r.ExitCode}";
            steps.Add($"{command.ToString().ToLowerInvariant()} {verdict}");
            checks.Add(new CheckResult(command.ToString(), r.ExitCode, r.TimedOut));
            if (!r.Succeeded)
            {
                return new AgentResult(false, string.Join("; ", steps));
            }
        }

        return new AgentResult(true, string.Join("; ", steps));
    }

    /// <summary>The newest uploaded patch (P04-F03) wins; the operator file drop stays as a fallback.</summary>
    private async Task<string?> ReadPatchAsync(Guid taskId, CancellationToken ct)
    {
        if (uploaded is not null && await uploaded.LatestAsync(taskId, ct) is { } stored)
        {
            return stored.Patch;
        }

        var file = new FileInfo(Path.Combine(options.ScriptRoot, $"{taskId:N}.patch"));
        if (!file.Exists || file.Length is 0 or > ScriptedAgentOptions.MaxPatchBytes)
        {
            return null;
        }

        return await File.ReadAllTextAsync(file.FullName, ct);
    }
}
