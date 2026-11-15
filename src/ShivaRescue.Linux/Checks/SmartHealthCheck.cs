using System.Globalization;
using System.Text.Json;
using ShivaRescue.Core;
using ShivaRescue.Domain;

namespace ShivaRescue.Linux.Checks;

/// <summary>
/// Drive health from SMART (SATA) and the NVMe health log, read with <c>smartctl --json</c>.
/// Reading these logs does not scan the disk surface, so it adds little load to a failing drive.
/// </summary>
public sealed class SmartHealthCheck(BlockDeviceReader reader, ICommandRunner runner, TimeProvider? time = null) : IDiagnosticCheck
{
    private static readonly TimeSpan PerDiskTimeout = TimeSpan.FromSeconds(45);

    private static readonly (int Bit, string Meaning)[] NvmeWarnings =
    [
        (0x01, "available spare below threshold"),
        (0x02, "temperature outside safe range"),
        (0x04, "reliability degraded by media errors"),
        (0x08, "drive switched to read-only mode"),
        (0x10, "volatile memory backup failed"),
        (0x20, "persistent memory region read-only"),
    ];

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "storage.health";

    public string Title => "Drive health (SMART / NVMe)";

    public TimeSpan Timeout => TimeSpan.FromMinutes(4);

    public async Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken)
    {
        var findings = new List<Finding>();
        var disks = await reader.ReadDisksAsync(cancellationToken);

        foreach (var disk in disks.Where(d => !BlockDeviceReader.IsRescueMedium(d)))
        {
            CommandResult result;
            try
            {
                result = await runner.RunAsync("smartctl", ["--json=c", "--all", disk.Path], PerDiskTimeout, cancellationToken);
            }
            catch (TimeoutException ex)
            {
                findings.Add(new Finding(Id, FindingStatus.Error, ex.Message + " The drive may be failing; image it before further tests.", disk.Name) { CollectedAt = _time.GetUtcNow() });
                continue;
            }

            findings.Add(Interpret(disk.Name, result, _time.GetUtcNow()));
        }

        return findings;
    }

    /// <summary>Turns smartctl output into one finding. Public so it can be tested with recorded output.</summary>
    public static Finding Interpret(string diskName, CommandResult result, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(result);
        const string check = "storage.health";

        if (result.ExitCode == 127)
        {
            return new Finding(check, FindingStatus.Error, "smartctl is not installed", diskName) { CollectedAt = now };
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(result.StandardOutput);
        }
        catch (JsonException)
        {
            return new Finding(check, FindingStatus.Error, "smartctl returned no readable output", diskName) { CollectedAt = now };
        }

        using (document)
        {
            var root = document.RootElement;
            var exitStatus = root.TryGetProperty("smartctl", out var meta) && meta.TryGetProperty("exit_status", out var es) ? es.GetInt32() : result.ExitCode;

            var evidence = new Dictionary<string, string>
            {
                ["tool"] = "smartctl " + Version(root),
                ["exitCode"] = exitStatus.ToString(CultureInfo.InvariantCulture),
            };
            AddText(evidence, root, "model", "model_name");
            AddText(evidence, root, "firmware", "firmware_version");
            if (root.TryGetProperty("power_on_time", out var pot) && pot.TryGetProperty("hours", out var hours))
            {
                evidence["powerOnHours"] = hours.GetInt64().ToString(CultureInfo.InvariantCulture);
            }

            if (root.TryGetProperty("temperature", out var temp) && temp.TryGetProperty("current", out var current))
            {
                evidence["temperatureC"] = current.GetInt32().ToString(CultureInfo.InvariantCulture);
            }

            // Bit 1: device could not be opened (no permission, unsupported USB bridge, missing disk).
            if ((exitStatus & 0x02) != 0)
            {
                var reason = Messages(root).FirstOrDefault() ?? "device could not be opened";
                var hint = reason.Contains("Permission denied", StringComparison.OrdinalIgnoreCase) ? " (run as root)" : string.Empty;
                return new Finding(check, FindingStatus.Error, $"Health data not available: {reason}{hint}", diskName) { Evidence = evidence, CollectedAt = now };
            }

            var problems = new List<string>();
            var status = FindingStatus.Pass;
            void Raise(FindingStatus level, string problem)
            {
                problems.Add(problem);
                if (level > status)
                {
                    status = level;
                }
            }

            var smartPassed = root.TryGetProperty("smart_status", out var ss) && ss.TryGetProperty("passed", out var passed) ? passed.GetBoolean() : (bool?)null;
            if (smartPassed == false || (exitStatus & 0x08) != 0)
            {
                Raise(FindingStatus.Critical, "drive reports failing health status");
            }

            if (root.TryGetProperty("nvme_smart_health_information_log", out var nvme))
            {
                InterpretNvme(nvme, evidence, Raise);
            }

            if (root.TryGetProperty("ata_smart_attributes", out var ata) && ata.TryGetProperty("table", out var table))
            {
                InterpretAta(table, evidence, Raise);
            }

            if (smartPassed is null && problems.Count == 0)
            {
                return new Finding(check, FindingStatus.Info, "Drive does not report health data", diskName) { Evidence = evidence, CollectedAt = now };
            }

            var summary = problems.Count > 0
                ? Capitalize(string.Join("; ", problems.Distinct()))
                : "Healthy" + Detail(evidence);
            return new Finding(check, status, summary, diskName) { Evidence = evidence, CollectedAt = now };
        }
    }

    private static void InterpretNvme(JsonElement log, Dictionary<string, string> evidence, Action<FindingStatus, string> raise)
    {
        var warning = Int(log, "critical_warning");
        var used = Int(log, "percentage_used");
        var spare = Int(log, "available_spare");
        var spareThreshold = Int(log, "available_spare_threshold");
        var mediaErrors = Long(log, "media_errors");

        evidence["criticalWarning"] = "0x" + warning.ToString("x2", CultureInfo.InvariantCulture);
        evidence["percentageUsed"] = used.ToString(CultureInfo.InvariantCulture);
        evidence["availableSpare"] = spare.ToString(CultureInfo.InvariantCulture);
        evidence["availableSpareThreshold"] = spareThreshold.ToString(CultureInfo.InvariantCulture);
        evidence["mediaErrors"] = mediaErrors.ToString(CultureInfo.InvariantCulture);

        foreach (var (bit, meaning) in NvmeWarnings)
        {
            if ((warning & bit) != 0)
            {
                raise(FindingStatus.Critical, "NVMe critical warning: " + meaning);
            }
        }

        if (used >= 100)
        {
            raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"rated endurance used up ({used}%)"));
        }

        if (mediaErrors > 0)
        {
            raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"{mediaErrors} media errors logged"));
        }
    }

    private static void InterpretAta(JsonElement table, Dictionary<string, string> evidence, Action<FindingStatus, string> raise)
    {
        long Raw(int id)
        {
            foreach (var attribute in table.EnumerateArray())
            {
                if (attribute.TryGetProperty("id", out var a) && a.GetInt32() == id
                    && attribute.TryGetProperty("raw", out var raw) && raw.TryGetProperty("value", out var value))
                {
                    return value.GetInt64();
                }
            }

            return 0;
        }

        var reallocated = Raw(5);
        var reportedUncorrectable = Raw(187);
        var pending = Raw(197);
        var offlineUncorrectable = Raw(198);

        evidence["reallocatedSectors"] = reallocated.ToString(CultureInfo.InvariantCulture);
        evidence["pendingSectors"] = pending.ToString(CultureInfo.InvariantCulture);
        evidence["offlineUncorrectable"] = offlineUncorrectable.ToString(CultureInfo.InvariantCulture);
        evidence["reportedUncorrectable"] = reportedUncorrectable.ToString(CultureInfo.InvariantCulture);

        if (pending > 0 || offlineUncorrectable > 0)
        {
            raise(FindingStatus.Critical, string.Create(CultureInfo.InvariantCulture, $"{pending + offlineUncorrectable} unreadable sectors"));
        }

        if (reallocated > 0)
        {
            raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"{reallocated} reallocated sectors"));
        }

        if (reportedUncorrectable > 0)
        {
            raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"{reportedUncorrectable} uncorrectable errors reported"));
        }
    }

    private static string Detail(Dictionary<string, string> evidence)
    {
        var parts = new List<string>();
        if (evidence.TryGetValue("powerOnHours", out var h))
        {
            parts.Add(long.Parse(h, CultureInfo.InvariantCulture).ToString("N0", CultureInfo.InvariantCulture) + " power-on hours");
        }

        if (evidence.TryGetValue("percentageUsed", out var u))
        {
            parts.Add(u + "% endurance used");
        }

        if (evidence.TryGetValue("temperatureC", out var t))
        {
            parts.Add(t + " °C");
        }

        return parts.Count == 0 ? string.Empty : " · " + string.Join(" · ", parts);
    }

    private static string Version(JsonElement root)
    {
        if (root.TryGetProperty("smartctl", out var meta) && meta.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Array)
        {
            return string.Join('.', v.EnumerateArray().Select(x => x.GetInt32().ToString(CultureInfo.InvariantCulture)));
        }

        return "unknown";
    }

    private static IEnumerable<string> Messages(JsonElement root)
    {
        if (root.TryGetProperty("smartctl", out var meta) && meta.TryGetProperty("messages", out var messages))
        {
            foreach (var m in messages.EnumerateArray())
            {
                if (m.TryGetProperty("string", out var s) && s.GetString() is { } text)
                {
                    yield return text;
                }
            }
        }
    }

    private static void AddText(Dictionary<string, string> evidence, JsonElement root, string key, string property)
    {
        if (root.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s)
        {
            evidence[key] = s.Trim();
        }
    }

    private static int Int(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

    private static long Long(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
