using System.Diagnostics;
using System.Text.Json;
using ShivaUsbCreator.Core.Abstractions;
using ShivaUsbCreator.Core.Models;

namespace ShivaUsbCreator.Cli.Platform;

internal sealed class WindowsUsbDiskEnumerator : IUsbDiskEnumerator
{
    private const string QueryScript =
        "$disks = Get-Disk | ForEach-Object { " +
        "$letters = @(Get-Partition -DiskNumber $_.Number -ErrorAction SilentlyContinue | Where-Object DriveLetter | ForEach-Object { [string]$_.DriveLetter }); " +
        "[PSCustomObject]@{ Number = [int]$_.Number; Model = [string]$_.FriendlyName; Size = [long]$_.Size; BusType = [string]$_.BusType; IsSystem = [bool]$_.IsSystem; IsBoot = [bool]$_.IsBoot; DriveLetters = $letters } }; " +
        "@($disks) | ConvertTo-Json -Depth 3 -Compress";

    public IReadOnlyList<UsbDiskInfo> ListDisks()
    {
        string json = RunPowerShell(QueryScript);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        using JsonDocument doc = JsonDocument.Parse(json);
        return ParseDisks(doc.RootElement);
    }

    private static List<UsbDiskInfo> ParseDisks(JsonElement root)
    {
        var result = new List<UsbDiskInfo>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in root.EnumerateArray())
            {
                result.Add(ParseDisk(item));
            }
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            result.Add(ParseDisk(root));
        }

        return result;
    }

    private static UsbDiskInfo ParseDisk(JsonElement item)
    {
        string busType = item.GetProperty("BusType").GetString() ?? string.Empty;
        bool isUsb = string.Equals(busType, "USB", StringComparison.OrdinalIgnoreCase);
        bool isSystem = item.GetProperty("IsSystem").GetBoolean() || item.GetProperty("IsBoot").GetBoolean();
        return new UsbDiskInfo(
            item.GetProperty("Number").GetInt32(),
            item.GetProperty("Model").GetString() ?? "Unknown",
            item.GetProperty("Size").GetInt64(),
            isUsb,
            isSystem,
            ReadLetters(item));
    }

    private static List<char> ReadLetters(JsonElement item)
    {
        var letters = new List<char>();
        if (!item.TryGetProperty("DriveLetters", out JsonElement prop))
        {
            return letters;
        }

        if (prop.ValueKind == JsonValueKind.String && prop.GetString() is { Length: > 0 } single)
        {
            letters.Add(single[0]);
        }
        else if (prop.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement elem in prop.EnumerateArray())
            {
                if (elem.GetString() is { Length: > 0 } s)
                {
                    letters.Add(s[0]);
                }
            }
        }

        return letters;
    }

    internal static string RunPowerShell(string script)
    {
        var psi = new ProcessStartInfo("powershell.exe") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(script);
        using Process process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start PowerShell.");
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"PowerShell failed (exit {process.ExitCode}): {stderr.Trim()}");
        }

        return stdout.Trim();
    }
}
