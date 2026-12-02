using Microsoft.Extensions.Configuration;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Infrastructure.Workspaces;

/// <summary>
/// P03-F03 limits. Mirrors are local bare repositories named {repositoryId:N}.git that an operator (later: the sync
/// worker) keeps; the workspace never contacts a remote. Network egress for package restore is limited at the host
/// (container egress allowlist), not here: see docs/ARCHITECTURE.md.
/// </summary>
public sealed class WorkspaceOptions
{
    public string MirrorRoot { get; set; } = Path.Combine(Path.GetTempPath(), "sdm-mirrors");
    public string ScratchRoot { get; set; } = Path.Combine(Path.GetTempPath(), "sdm-workspaces");
    public string GitPath { get; set; } = "git";
    public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromMinutes(10);
    public long MaxDiskBytes { get; set; } = 2L * 1024 * 1024 * 1024;
    public int MaxOutputChars { get; set; } = 65_536;

    /// <summary>Executable plus arguments per allowlisted command. Configurable for tests and other toolchains.</summary>
    public Dictionary<WorkspaceCommand, string[]> Commands { get; set; } = new()
    {
        [WorkspaceCommand.Restore] = ["dotnet", "restore"],
        [WorkspaceCommand.Build] = ["dotnet", "build", "--no-restore", "-c", "Release"],
        [WorkspaceCommand.Test] = ["dotnet", "test", "--no-build", "-c", "Release"],
        [WorkspaceCommand.Format] = ["dotnet", "format", "--verify-no-changes", "--no-restore"],
    };

    public static WorkspaceOptions From(IConfiguration c)
    {
        var o = new WorkspaceOptions();
        o.MirrorRoot = c["Workspace:MirrorRoot"] ?? o.MirrorRoot;
        o.ScratchRoot = c["Workspace:ScratchRoot"] ?? o.ScratchRoot;
        o.CommandTimeout = TimeSpan.FromSeconds(c.GetValue("Workspace:CommandTimeoutSeconds", (int)o.CommandTimeout.TotalSeconds));
        o.MaxDiskBytes = c.GetValue("Workspace:MaxDiskMegabytes", o.MaxDiskBytes / (1024 * 1024)) * 1024 * 1024;
        return o;
    }
}
