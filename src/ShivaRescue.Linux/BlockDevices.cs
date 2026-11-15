using System.Globalization;
using System.Text.Json;

namespace ShivaRescue.Linux;

public sealed record BlockDevice(
    string Name,
    string Path,
    string Type,
    long SizeBytes,
    string? Model,
    string? Serial,
    string? Transport,
    bool ReadOnly,
    bool Removable,
    string? FileSystem,
    string? Label,
    string? PartitionTable,
    IReadOnlyList<string> MountPoints,
    IReadOnlyList<BlockDevice> Children)
{
    public IEnumerable<BlockDevice> SelfAndDescendants() => Children.SelectMany(c => c.SelfAndDescendants()).Prepend(this);
}

/// <summary>Reads the block device tree from <c>lsblk --json</c>.</summary>
public sealed class BlockDeviceReader(ICommandRunner runner)
{
    public const string RescueDataLabel = "SHIVA_DATA";
    public const string LiveMediumMount = "/run/live/medium";

    private static readonly string[] Arguments =
    [
        "--json", "--bytes", "--tree",
        "--output", "NAME,PATH,TYPE,SIZE,MODEL,SERIAL,TRAN,RO,RM,FSTYPE,LABEL,PTTYPE,MOUNTPOINTS",
    ];

    public async Task<IReadOnlyList<BlockDevice>> ReadDisksAsync(CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync("lsblk", Arguments, TimeSpan.FromSeconds(15), cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"lsblk failed (exit {result.ExitCode}): {result.StandardError.Trim()}");
        }

        return Parse(result.StandardOutput);
    }

    /// <summary>Parses lsblk JSON. Returns physical disks only (no loop, RAM or optical devices).</summary>
    public static IReadOnlyList<BlockDevice> Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.GetProperty("blockdevices")
            .EnumerateArray()
            .Select(ParseDevice)
            .Where(d => d.Type == "disk" && !d.Name.StartsWith("zram", StringComparison.Ordinal))];
    }

    /// <summary>True for the rescue medium itself: it carries the data partition or the live system.</summary>
    public static bool IsRescueMedium(BlockDevice disk)
    {
        ArgumentNullException.ThrowIfNull(disk);
        return disk.SelfAndDescendants().Any(d =>
            string.Equals(d.Label, RescueDataLabel, StringComparison.Ordinal)
            || d.MountPoints.Contains(LiveMediumMount, StringComparer.Ordinal));
    }

    private static BlockDevice ParseDevice(JsonElement e)
    {
        var children = e.TryGetProperty("children", out var c) && c.ValueKind == JsonValueKind.Array
            ? [.. c.EnumerateArray().Select(ParseDevice)]
            : Array.Empty<BlockDevice>();

        return new BlockDevice(
            Name: Text(e, "name") ?? "?",
            Path: Text(e, "path") ?? "/dev/" + Text(e, "name"),
            Type: Text(e, "type") ?? "?",
            SizeBytes: Number(e, "size"),
            Model: Text(e, "model")?.Trim(),
            Serial: Text(e, "serial")?.Trim(),
            Transport: Text(e, "tran"),
            ReadOnly: Flag(e, "ro"),
            Removable: Flag(e, "rm"),
            FileSystem: Text(e, "fstype"),
            Label: Text(e, "label"),
            PartitionTable: Text(e, "pttype"),
            MountPoints: MountPoints(e),
            Children: children);
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static long Number(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v))
        {
            return 0;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetInt64(),
            JsonValueKind.String when long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
            _ => 0,
        };
    }

    // util-linux 2.37+ writes booleans; older versions write "0"/"1".
    private static bool Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || (v.ValueKind == JsonValueKind.String && v.GetString() == "1"));

    private static string[] MountPoints(JsonElement e)
    {
        if (e.TryGetProperty("mountpoints", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            return [.. list.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String).Select(m => m.GetString()!)];
        }

        return Text(e, "mountpoint") is { } single ? [single] : [];
    }
}
