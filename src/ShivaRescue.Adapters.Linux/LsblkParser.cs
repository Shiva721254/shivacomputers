using System.Globalization;
using System.Text.Json;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;

namespace ShivaRescue.Adapters.Linux;

/// <summary>Parses <c>lsblk --json</c> into the platform-neutral <see cref="StorageDevice"/> model.</summary>
public static class LsblkParser
{
    public const string LiveMediumMount = "/run/live/medium";

    /// <summary>Labels of the rescue drive and technician drives; the read-only guard leaves these writable.</summary>
    public static readonly IReadOnlySet<string> TechnicianLabels = new HashSet<string>(StringComparer.Ordinal)
    {
        "SHIVA_RESCUE", "SHIVA_DATA", "SHIVA_VAULT", "Ventoy", "VTOYEFI",
    };

    public static readonly IReadOnlyList<string> Columns = ["NAME", "PATH", "TYPE", "SIZE", "MODEL", "SERIAL", "TRAN", "RO", "RM", "FSTYPE", "LABEL", "PTTYPE", "MOUNTPOINTS"];

    /// <summary>Physical disks only: loop, RAM, zram and optical devices are skipped.</summary>
    public static IReadOnlyList<StorageDevice> Parse(string json, SerialHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.GetProperty("blockdevices")
            .EnumerateArray()
            .Where(e => Text(e, "type") == "disk" && !(Text(e, "name") ?? string.Empty).StartsWith("zram", StringComparison.Ordinal))
            .Select(e => ToDevice(e, hasher))];
    }

    private static StorageDevice ToDevice(JsonElement e, SerialHasher hasher)
    {
        var children = e.TryGetProperty("children", out var c) && c.ValueKind == JsonValueKind.Array
            ? [.. c.EnumerateArray()]
            : new List<JsonElement>();

        var partitions = children.Where(p => Text(p, "type") == "part").Select(p => new StoragePartition(
            Name: Text(p, "name") ?? "?",
            SizeBytes: Number(p, "size"),
            FileSystem: Text(p, "fstype"),
            Label: Text(p, "label"),
            ReadOnly: Flag(p, "ro"),
            Encryption: Text(p, "fstype") switch
            {
                "BitLocker" => VolumeEncryption.BitLocker,
                "crypto_LUKS" => VolumeEncryption.Luks,
                _ => VolumeEncryption.None,
            })).ToList();

        var labels = children.Select(p => Text(p, "label")).Append(Text(e, "label")).OfType<string>();
        var mounts = children.SelectMany(MountPoints).Concat(MountPoints(e));
        var isRescue = labels.Any(TechnicianLabels.Contains) || mounts.Contains(LiveMediumMount, StringComparer.Ordinal);

        return new StorageDevice(
            Name: Text(e, "name") ?? "?",
            Path: Text(e, "path") ?? "/dev/" + Text(e, "name"),
            Model: Text(e, "model")?.Trim(),
            SizeBytes: Number(e, "size"),
            Transport: Text(e, "tran"),
            PartitionTable: Text(e, "pttype"),
            Removable: Flag(e, "rm"),
            ReadOnly: Flag(e, "ro"),
            SerialHash: hasher.Hash(Text(e, "serial")),
            IsRescueMedium: isRescue,
            Partitions: partitions);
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

    private static IEnumerable<string> MountPoints(JsonElement e)
    {
        if (e.TryGetProperty("mountpoints", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            return [.. list.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.String).Select(m => m.GetString()!)];
        }

        return Text(e, "mountpoint") is { } single ? [single] : [];
    }
}
