using System.Globalization;
using System.Text.Json;
using ShivaRescue.Application.Abstractions;

namespace ShivaRescue.Adapters.Linux;

/// <summary>
/// Maps <c>smartctl --json</c> output to <see cref="DriveHealthMetrics"/>. It only extracts values;
/// judging them is done once, by <c>StorageRules</c>, for every platform.
/// </summary>
public static class SmartctlParser
{
    public static (DriveHealthMetrics? Metrics, string? Error) Parse(string json, int? processExitCode)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return (null, "smartctl returned no readable output");
        }

        using (document)
        {
            var root = document.RootElement;
            var exitStatus = root.TryGetProperty("smartctl", out var meta) && meta.TryGetProperty("exit_status", out var es) ? es.GetInt32() : processExitCode ?? 0;

            // Bit 1: the device could not be opened (no permission, unsupported USB bridge, disk gone).
            if ((exitStatus & 0x02) != 0)
            {
                var reason = Messages(root).FirstOrDefault() ?? "device could not be opened";
                var hint = reason.Contains("Permission denied", StringComparison.OrdinalIgnoreCase) ? " (run as root)" : string.Empty;
                return (null, reason + hint);
            }

            bool? passed = root.TryGetProperty("smart_status", out var ss) && ss.TryGetProperty("passed", out var p) ? p.GetBoolean() : null;
            if ((exitStatus & 0x08) != 0)
            {
                passed = false; // smartctl: "SMART status check returned DISK FAILING"
            }

            var nvme = root.TryGetProperty("nvme_smart_health_information_log", out var n) ? n : (JsonElement?)null;
            var ata = root.TryGetProperty("ata_smart_attributes", out var a) && a.TryGetProperty("table", out var t) ? t : (JsonElement?)null;

            var metrics = new DriveHealthMetrics
            {
                Protocol = nvme is not null ? "NVMe" : ata is not null ? "ATA" : DeviceProtocol(root),
                Tool = "smartctl " + Version(root),
                ToolExitCode = exitStatus,
                OverallPassed = passed,
                Model = Text(root, "model_name"),
                Firmware = Text(root, "firmware_version"),
                PowerOnHours = root.TryGetProperty("power_on_time", out var pot) && pot.TryGetProperty("hours", out var h) ? h.GetInt64() : null,
                TemperatureC = root.TryGetProperty("temperature", out var temp) && temp.TryGetProperty("current", out var cur) ? cur.GetInt32() : null,
                NvmeCriticalWarning = nvme is { } nv1 ? Int(nv1, "critical_warning") : null,
                PercentageUsed = nvme is { } nv2 ? Int(nv2, "percentage_used") : null,
                AvailableSpare = nvme is { } nv3 ? Int(nv3, "available_spare") : null,
                AvailableSpareThreshold = nvme is { } nv4 ? Int(nv4, "available_spare_threshold") : null,
                MediaErrors = nvme is { } nv5 ? Long(nv5, "media_errors") : null,
                ReallocatedSectors = ata is { } a1 ? Raw(a1, 5) : null,
                ReportedUncorrectable = ata is { } a2 ? Raw(a2, 187) : null,
                PendingSectors = ata is { } a3 ? Raw(a3, 197) : null,
                OfflineUncorrectable = ata is { } a4 ? Raw(a4, 198) : null,
            };
            return (metrics, null);
        }
    }

    private static long? Raw(JsonElement table, int id)
    {
        foreach (var attribute in table.EnumerateArray())
        {
            if (attribute.TryGetProperty("id", out var a) && a.GetInt32() == id
                && attribute.TryGetProperty("raw", out var raw) && raw.TryGetProperty("value", out var value))
            {
                return value.GetInt64();
            }
        }

        return null;
    }

    private static string DeviceProtocol(JsonElement root) =>
        root.TryGetProperty("device", out var d) && Text(d, "protocol") is { } protocol ? protocol : "Unknown";

    private static string Version(JsonElement root) =>
        root.TryGetProperty("smartctl", out var meta) && meta.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Array
            ? string.Join('.', v.EnumerateArray().Select(x => x.GetInt32().ToString(CultureInfo.InvariantCulture)))
            : "unknown";

    private static IEnumerable<string> Messages(JsonElement root)
    {
        if (root.TryGetProperty("smartctl", out var meta) && meta.TryGetProperty("messages", out var messages))
        {
            foreach (var m in messages.EnumerateArray())
            {
                if (Text(m, "string") is { } text)
                {
                    yield return text;
                }
            }
        }
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s.Trim() : null;

    private static int? Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    private static long? Long(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
}
