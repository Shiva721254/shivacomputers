using System.Security.Cryptography;
using System.Text;

namespace Shiva.DevOps.Domain;

/// <summary>One changed file as observed in the workspace after the agent ran (git blob ids, file modes, SHA-256).</summary>
public sealed record FileChange(string Path, ChangeKind Kind, string? OldBlob, string? NewBlob, string? OldMode, string? NewMode, string? Sha256);

/// <summary>Parsed test report (P04-T00): counts plus a bounded list of failing test names.</summary>
public sealed record TestSummary(int Total, int Passed, int Failed, int Skipped, IReadOnlyList<string> FailingTests)
{
    public const int MaxFailingNames = 20;
    public const int MaxNameLength = 300;
}

/// <summary>Outcome of one allowlisted command, recorded with the candidate.</summary>
public sealed record CheckResult(string Command, int ExitCode, bool TimedOut);

/// <summary>
/// SDM-P03-F05 scope verification. Every changed file must match a grant scope rule exactly: same binding, path and
/// change kind; the old blob and mode the rule expects; the mode the rule allows. Mode-only changes, renames (seen as
/// delete + create) outside the rules, symlinks and an empty change set are rejected.
/// </summary>
public static class CandidateScope
{
    public static string? Violation(IReadOnlyList<FileChange> changes, IReadOnlyList<ScopeRule> rules)
    {
        if (changes.Count == 0)
        {
            return "no_changes";
        }

        foreach (var c in changes)
        {
            if (Check(c, rules) is { } problem)
            {
                return $"{problem}: {c.Path}";
            }
        }

        return null;
    }

    private static string? Check(FileChange c, IReadOnlyList<ScopeRule> rules)
    {
        var rule = rules.FirstOrDefault(r => string.Equals(r.Path, c.Path, StringComparison.Ordinal));
        if (rule is null)
        {
            return "outside_scope";
        }

        if (rule.ChangeKind != c.Kind)
        {
            return "change_kind";
        }

        if ((rule.ExpectedBlob is not null && rule.ExpectedBlob != c.OldBlob) || (rule.ExpectedMode is not null && rule.ExpectedMode != c.OldMode))
        {
            return "baseline_drift";
        }

        if (c.Kind != ChangeKind.Delete && (c.NewMode == "120000" || (rule.AllowedMode is not null && rule.AllowedMode != c.NewMode)))
        {
            return "mode";
        }

        return c.Kind == ChangeKind.Modify && c.OldBlob == c.NewBlob ? "mode_only" : null;
    }
}

/// <summary>
/// The immutable, verified result of one execution: the patch, every changed file with its SHA-256, the check results
/// and a canonical SDM-CANON-2 digest over all of it. Reviews (F06) and the owner decision (F07) bind to the digest.
/// </summary>
public sealed class ExecutionCandidate
{
    public const int MaxPatchBytes = 1_048_576;

    private ExecutionCandidate()
    {
        BaselineCommit = BaselineTree = Patch = PatchSha256 = Document = Digest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ExecutionId { get; private set; }
    public Guid TaskId { get; private set; }
    public long Fence { get; private set; }
    public string BaselineCommit { get; private set; }
    public string BaselineTree { get; private set; }
    public string Patch { get; private set; }
    public string PatchSha256 { get; private set; }
    public string Document { get; private set; }
    public string Digest { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ExecutionCandidate Create(ExecutionRequest execution, long fence, string commit, string tree, string patch,
        IReadOnlyList<FileChange> files, IReadOnlyList<CheckResult> checks, TestSummary? tests, DateTimeOffset now)
    {
        if (Encoding.UTF8.GetByteCount(patch) > MaxPatchBytes)
        {
            throw new GovernanceRuleException("candidate_too_large", "The candidate patch exceeds 1 MB.");
        }

        var patchSha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(patch)));
        var document = Canonical.SerializeText(Canonical.Obj(
            ("baseline", Canonical.Obj(("commit", commit), ("tree", tree))),
            ("checks", checks.Select(c => (object?)Canonical.Obj(("command", c.Command), ("exitCode", c.ExitCode), ("timedOut", c.TimedOut))).ToList()),
            ("executionId", execution.Id),
            ("fence", fence),
            ("files", files.OrderBy(f => f.Path, StringComparer.Ordinal).Select(FileObject).ToList()),
            ("kind", "execution-candidate"),
            ("patchSha256", patchSha),
            ("schemaVersion", 2),
            ("taskId", execution.TaskId),
            ("tests", tests is null ? null : Canonical.Obj(("failed", tests.Failed), ("failingTests", tests.FailingTests.Select(n => (object?)n).ToList()),
                ("passed", tests.Passed), ("skipped", tests.Skipped), ("total", tests.Total)))));
        return new ExecutionCandidate
        {
            Id = Guid.CreateVersion7(),
            ProjectId = execution.ProjectId,
            ExecutionId = execution.Id,
            TaskId = execution.TaskId,
            Fence = fence,
            BaselineCommit = commit,
            BaselineTree = tree,
            Patch = patch,
            PatchSha256 = patchSha,
            Document = document,
            Digest = Canonical.Digest("execution-candidate", document),
            CreatedAt = GovText.Micro(now),
        };
    }

    private static object? FileObject(FileChange f) => Canonical.Obj(("changeKind", f.Kind.ToString()), ("newBlob", f.NewBlob), ("newMode", f.NewMode),
        ("oldBlob", f.OldBlob), ("oldMode", f.OldMode), ("path", f.Path), ("sha256", f.Sha256));
}
