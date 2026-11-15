using System.Text.Json;
using System.Text.RegularExpressions;
using ShivaRescue.Domain;

namespace ShivaRescue.Infrastructure.Commands;

/// <summary>One approved tool. Anything not described here cannot be executed.</summary>
public sealed record ToolDefinition
{
    public required string Id { get; init; }

    /// <summary>Platforms: linux, windows, winpe.</summary>
    public required IReadOnlyList<string> Platforms { get; init; }

    /// <summary>File name of the executable (never a path supplied by a caller).</summary>
    public required string Executable { get; init; }

    /// <summary>Directories searched in order. Relative entries are resolved against the tools root.</summary>
    public required IReadOnlyList<string> SearchPaths { get; init; }

    public required SafetyClass SafetyClass { get; init; }

    /// <summary>True when the tool only reads device metadata (no customer content), so it may run without a job.</summary>
    public bool MetadataOnly { get; init; }

    public required TimeSpan MaxTimeout { get; init; }

    /// <summary>Exact flags and literal values the tool may receive.</summary>
    public required IReadOnlySet<string> AllowedArguments { get; init; }

    /// <summary>Pattern every device argument must match, or null when the tool takes no device.</summary>
    public Regex? DevicePattern { get; init; }

    /// <summary>Expected SHA-256 of the executable, for tools shipped on the shared partition.</summary>
    public string? Sha256 { get; init; }

    public bool SupportsPlatform(string platform) => Platforms.Contains(platform, StringComparer.Ordinal);
}

/// <summary>
/// The allow-list of external tools (schema <c>shiva.rescue.tools/1.0</c>), loaded from
/// <c>Configuration/tool-manifest.json</c>. Loading fails on any unknown or unsafe entry.
/// </summary>
public sealed class ToolManifest
{
    public const string Schema = "shiva.rescue.tools/1.0";

    private static readonly HashSet<string> KnownPlatforms = ["linux", "windows", "winpe"];
    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9-]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ExecutablePattern = new(@"^[A-Za-z0-9._+-]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly Dictionary<string, ToolDefinition> _tools;

    private ToolManifest(string version, IEnumerable<ToolDefinition> tools)
    {
        Version = version;
        _tools = tools.ToDictionary(t => t.Id, StringComparer.Ordinal);
    }

    public string Version { get; }

    public IReadOnlyCollection<ToolDefinition> Tools => _tools.Values;

    public ToolDefinition? Find(string id) => _tools.GetValueOrDefault(id);

    public static ToolManifest Load(string path) => Parse(File.ReadAllText(path));

    public static ToolManifest Parse(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        var root = document.RootElement;
        Require(root.GetProperty("schema").GetString() == Schema, $"Tool manifest schema must be '{Schema}'.");
        var version = root.GetProperty("version").GetString() ?? "0";

        var tools = new List<ToolDefinition>();
        foreach (var e in root.GetProperty("tools").EnumerateArray())
        {
            var id = e.GetProperty("id").GetString() ?? string.Empty;
            Require(IdPattern.IsMatch(id), $"Invalid tool id '{id}'.");
            Require(tools.TrueForAll(t => t.Id != id), $"Tool '{id}' is defined twice.");

            var platforms = e.GetProperty("platforms").EnumerateArray().Select(p => p.GetString() ?? string.Empty).ToList();
            Require(platforms.Count > 0 && platforms.TrueForAll(KnownPlatforms.Contains), $"Tool '{id}': unknown platform.");

            var executable = e.GetProperty("executable").GetString() ?? string.Empty;
            Require(ExecutablePattern.IsMatch(executable), $"Tool '{id}': executable must be a plain file name.");

            var safety = (e.GetProperty("safetyClass").GetString() ?? string.Empty) switch
            {
                "R" => SafetyClass.Read,
                "C" => SafetyClass.CopyOut,
                "W" => SafetyClass.Write,
                "D" => SafetyClass.Destructive,
                var other => throw new InvalidDataException($"Tool '{id}': unknown safety class '{other}'."),
            };

            var metadataOnly = e.TryGetProperty("metadataOnly", out var m) && m.GetBoolean();
            Require(!metadataOnly || safety == SafetyClass.Read, $"Tool '{id}': only read-only tools can be metadata-only.");

            var seconds = e.GetProperty("maxTimeoutSeconds").GetInt32();
            Require(seconds is > 0 and <= 7200, $"Tool '{id}': maxTimeoutSeconds must be 1–7200.");

            Regex? devicePattern = null;
            if (e.TryGetProperty("devicePattern", out var dp) && dp.GetString() is { Length: > 0 } pattern)
            {
                Require(pattern.StartsWith('^') && pattern.EndsWith('$'), $"Tool '{id}': devicePattern must be anchored with ^ and $.");
                devicePattern = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            }

            string? sha256 = null;
            if (e.TryGetProperty("sha256", out var sh) && sh.GetString() is { Length: > 0 } hash)
            {
                Require(hash.Length == 64 && hash.All(Uri.IsHexDigit), $"Tool '{id}': sha256 must be 64 hex characters.");
                sha256 = hash.ToLowerInvariant();
            }

            tools.Add(new ToolDefinition
            {
                Id = id,
                Platforms = platforms,
                Executable = executable,
                SearchPaths = [.. e.GetProperty("searchPaths").EnumerateArray().Select(p => p.GetString() ?? string.Empty)],
                SafetyClass = safety,
                MetadataOnly = metadataOnly,
                MaxTimeout = TimeSpan.FromSeconds(seconds),
                AllowedArguments = e.GetProperty("allowedArguments").EnumerateArray().Select(a => a.GetString() ?? string.Empty).ToHashSet(StringComparer.Ordinal),
                DevicePattern = devicePattern,
                Sha256 = sha256,
            });
        }

        return new ToolManifest(version, tools);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException(message);
        }
    }
}
