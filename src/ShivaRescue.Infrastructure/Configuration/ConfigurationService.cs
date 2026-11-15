using ShivaRescue.Application.Security;
using ShivaRescue.Infrastructure.Commands;
using ShivaRescue.Infrastructure.Workflows;

namespace ShivaRescue.Infrastructure.Configuration;

/// <summary>
/// Locates configuration (tool manifest and workflows) and output folders.
/// Search order for the configuration root: explicit option, <c>SHIVA_CONFIG_DIR</c>, the folder next to the
/// executable, then the copy installed in the live image. Configuration on the shared partition is not
/// used until manifest signatures are verified (ADR-0011).
/// </summary>
public sealed class ConfigurationService
{
    public const string ImageConfigurationRoot = "/usr/local/share/shiva-rescue/Configuration";
    public const string HashKeyFile = "/etc/shiva-rescue/hash.key";

    private ConfigurationService(string root) => Root = root;

    public string Root { get; }

    public string ToolManifestPath => Path.Combine(Root, "tool-manifest.json");

    public string WorkflowsDirectory => Path.Combine(Root, "workflows");

    /// <summary>Tools shipped on the shared partition; relative tool search paths resolve here.</summary>
    public string ToolsRoot => Path.GetFullPath(Path.Combine(Root, "..", "Tools"));

    public static ConfigurationService Locate(string? explicitRoot = null)
    {
        string?[] candidates =
        [
            explicitRoot,
            Environment.GetEnvironmentVariable("SHIVA_CONFIG_DIR"),
            Path.Combine(AppContext.BaseDirectory, "Configuration"),
            ImageConfigurationRoot,
        ];

        foreach (var candidate in candidates.Where(c => !string.IsNullOrWhiteSpace(c)))
        {
            if (File.Exists(Path.Combine(candidate!, "tool-manifest.json")))
            {
                return new ConfigurationService(Path.GetFullPath(candidate!));
            }
        }

        throw new DirectoryNotFoundException(
            "No configuration found (tool-manifest.json). Use --config <dir> or set SHIVA_CONFIG_DIR.");
    }

    public ToolManifest LoadToolManifest() => ToolManifest.Load(ToolManifestPath);

    public IReadOnlyList<LoadedWorkflow> LoadWorkflows() => WorkflowJsonLoader.LoadDirectory(WorkflowsDirectory);

    /// <summary>Default reports folder: <c>SHIVA_REPORTS_DIR</c>, the encrypted vault if mounted, else ./reports.</summary>
    public static string DefaultReportsDirectory()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable("SHIVA_REPORTS_DIR");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            return fromEnvironment;
        }

        const string vault = "/srv/shiva-vault/Reports";
        return Directory.Exists(vault) ? vault : Path.Combine(Environment.CurrentDirectory, "reports");
    }

    /// <summary>
    /// Serial-hash key from <c>/etc/shiva-rescue/hash.key</c>. Falls back to a fixed development key,
    /// which the host must announce, because hashes made with it are not private.
    /// </summary>
    public static (SerialHasher Hasher, bool IsDevelopmentKey) CreateHasher(string keyFile = HashKeyFile)
    {
        return File.Exists(keyFile)
            ? (new SerialHasher(File.ReadAllBytes(keyFile)), false)
            : (new SerialHasher("shiva-rescue-development-key-not-for-production"u8.ToArray()), true);
    }
}
