using System.Security.Cryptography;
using System.Text;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure.Workspaces;

/// <summary>
/// SDM-P03-F03. Clones the local mirror of the bound repository into a fresh directory, checks out the declared commit
/// detached, verifies the declared tree, and removes the origin so the workspace has no way back to any repository.
/// </summary>
public sealed class GitWorkspaceFactory(WorkspaceOptions options) : IWorkspaceFactory
{
    public async Task<IExecutionWorkspace> CreateAsync(ExecutionLease lease, CancellationToken ct)
    {
        var mirror = Path.Combine(options.MirrorRoot, $"{lease.Baseline.RepositoryId:N}.git");
        if (!Directory.Exists(mirror))
        {
            throw new WorkspaceException("baseline_unavailable", "No local mirror exists for the bound repository.");
        }

        var root = Path.Combine(options.ScratchRoot, $"{lease.ExecutionId:N}-{lease.Fence}");
        var workspace = new GitWorkspace(root, lease.Baseline, options);
        try
        {
            Directory.CreateDirectory(options.ScratchRoot);
            await PrepareAsync(workspace, mirror, ct);
            return workspace;
        }
        catch
        {
            await workspace.DisposeAsync();
            throw;
        }
    }

    private async Task PrepareAsync(GitWorkspace w, string mirror, CancellationToken ct)
    {
        await w.GitAsync(options.ScratchRoot, ct, "clone", "--quiet", "--no-checkout", "--no-hardlinks", mirror, w.Root);
        await w.GitAsync(w.Root, ct, "-c", "advice.detachedHead=false", "checkout", "--quiet", "--detach", w.Baseline.CommitSha);
        var tree = (await w.GitAsync(w.Root, ct, "rev-parse", "HEAD^{tree}")).Trim();
        if (!string.Equals(tree, w.Baseline.TreeSha, StringComparison.Ordinal))
        {
            throw new WorkspaceException("baseline_mismatch", "The checked-out tree does not match the declared baseline tree.");
        }

        await w.GitAsync(w.Root, ct, "remote", "remove", "origin");
        if (w.DiskUsage() > options.MaxDiskBytes)
        {
            throw new WorkspaceException("disk_limit", "The baseline checkout exceeds the workspace disk limit.");
        }
    }
}

internal sealed class GitWorkspace(string root, ExecutionBaseline baseline, WorkspaceOptions options) : IExecutionWorkspace
{
    public string Root { get; } = root;
    public ExecutionBaseline Baseline { get; } = baseline;
    private string Home => Root + ".home";

    public async Task<CommandResult> RunAsync(WorkspaceCommand command, CancellationToken ct)
    {
        if (!options.Commands.TryGetValue(command, out var argv) || argv.Length == 0)
        {
            throw new WorkspaceException("command_not_allowed", $"{command} is not configured.");
        }

        Directory.CreateDirectory(Home);
        var r = await SandboxProcess.RunAsync(argv, Root, Home, options.CommandTimeout, options.MaxOutputChars, ct);
        var overDisk = DiskUsage() > options.MaxDiskBytes;
        return new CommandResult(command, r.ExitCode, r.TimedOut, overDisk, r.Output);
    }

    public async Task<IReadOnlyList<string>> ApplyPatchAsync(string patch, CancellationToken ct)
    {
        var file = Path.Combine(Home, "change.patch");
        Directory.CreateDirectory(Home);
        await File.WriteAllTextAsync(file, patch, ct);
        try
        {
            await GitAsync(Root, ct, "apply", "--check", "--whitespace=nowarn", file);
            var files = await GitAsync(Root, ct, "apply", "--numstat", file);
            await GitAsync(Root, ct, "apply", "--whitespace=nowarn", file);
            return files.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split('\t')[^1].Trim()).ToList();
        }
        catch (WorkspaceException)
        {
            throw new WorkspaceException("patch_rejected", "The prepared patch does not apply to the declared baseline.");
        }
        finally
        {
            File.Delete(file);
        }
    }

    public async Task<(string Patch, IReadOnlyList<FileChange> Files)> CaptureAsync(CancellationToken ct)
    {
        await GitAsync(Root, ct, "add", "--all");
        var patch = await DiffToFileAsync(ct, "--binary", "--full-index");
        var raw = await DiffToFileAsync(ct, "--raw", "-z", "--no-abbrev");
        return (patch, ParseRaw(raw));
    }

    public async Task<TestSummary?> CollectTestReportAsync(CancellationToken ct)
    {
        // Untracked files including ignored ones (TestResults folders are usually git-ignored).
        var listed = await GitAsync(Root, ct, "-c", "core.quotepath=false", "ls-files", "--others");
        var reports = listed.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.EndsWith(".trx", StringComparison.OrdinalIgnoreCase))
            .Select(p => Path.GetFullPath(Path.Combine(Root, p)))
            .Where(p => p.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(p))
            .ToList();
        var summary = TrxReport.Combine(reports);
        foreach (var report in reports)
        {
            File.Delete(report);
        }

        return summary;
    }

    /// <summary>git writes the diff to a file so bytes (CRLF, binary hunks) are kept exactly; output pipes are line-based.</summary>
    private async Task<string> DiffToFileAsync(CancellationToken ct, params string[] format)
    {
        var file = Path.Combine(Home, "capture.out");
        await GitAsync(Root, ct, ["-c", "core.quotepath=false", "diff", "--cached", "--no-renames", "--no-ext-diff", "--no-color", .. format, $"--output={file}"]);
        try
        {
            return Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file, ct));
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>Parses <c>:oldmode newmode oldsha newsha status NUL path NUL</c> records.</summary>
    private List<FileChange> ParseRaw(string raw)
    {
        var parts = raw.Split('\0');
        var changes = new List<FileChange>();
        for (var i = 0; i + 1 < parts.Length && parts[i].StartsWith(':'); i += 2)
        {
            var f = parts[i][1..].Split(' ');
            var path = parts[i + 1];
            var kind = f[4] switch { "A" => ChangeKind.Create, "D" => ChangeKind.Delete, _ => ChangeKind.Modify };
            changes.Add(new FileChange(path, kind, NullIfZero(f[2]), NullIfZero(f[3]), NullIfZero(f[0]), NullIfZero(f[1]),
                kind == ChangeKind.Delete ? null : FileSha256(path)));
        }

        return changes;
    }

    private static string? NullIfZero(string value) => value.Trim('0').Length == 0 ? null : value;

    private string FileSha256(string path)
    {
        using var stream = File.OpenRead(Path.Combine(Root, path));
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    internal async Task<string> GitAsync(string workDir, CancellationToken ct, params string[] args)
    {
        Directory.CreateDirectory(Home);
        var r = await SandboxProcess.RunAsync([options.GitPath, .. args], workDir, Home, options.CommandTimeout, options.MaxOutputChars, ct);
        return r.ExitCode == 0 && !r.TimedOut ? r.Output : throw new WorkspaceException("git_failed", $"git {args[0]} failed.");
    }

    /// <summary>Bytes used by the checkout and its private home (package cache included).</summary>
    internal long DiskUsage() => Size(Root) + Size(Home);

    private static long Size(string dir) =>
        Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;

    public ValueTask DisposeAsync()
    {
        Delete(Root);
        Delete(Home);
        return ValueTask.CompletedTask;
    }

    private static void Delete(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return;
        }

        foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            f.Attributes = FileAttributes.Normal;   // git object files are read-only on Windows
        }

        Directory.Delete(dir, recursive: true);
    }
}
