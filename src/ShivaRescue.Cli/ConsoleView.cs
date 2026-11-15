using System.Globalization;
using ShivaRescue.Core;
using ShivaRescue.Domain;
using ShivaRescue.Linux;
using ShivaRescue.Linux.Checks;

namespace ShivaRescue.Cli;

/// <summary>Terminal output for technicians. Everything shown passes through the redactor.</summary>
internal sealed class ConsoleView(TextWriter output, bool useColor)
{
    private const string Reset = "\e[0m";
    private const string Bold = "\e[1m";
    private const string Dim = "\e[2m";

    public void Help(string version)
    {
        output.WriteLine($"""
            Shiva Rescue OS technician tool {version}

            Usage:
              shiva-rescue scan [--job SC-2026-0142] [--out report.json] [--no-color]
                  Run the standard read-only scan. Exit code 2 means a critical finding.
              shiva-rescue devices
                  List disks and partitions. The rescue medium is marked.
              shiva-rescue version
              shiva-rescue help

            All checks are read-only (safety class R). Run as root for drive health and the OEM key check.
            """);
    }

    public void Header(string version, JobNumber? job, bool privileged, bool developmentKey)
    {
        output.WriteLine($"{Style(Bold)}Shiva Rescue OS · system scan{Style(Reset)} {Style(Dim)}v{version}{(job is null ? string.Empty : " · " + job)}{Style(Reset)}");
        output.WriteLine($"{Style(Dim)}Read-only checks. Nothing on this computer will be changed.{Style(Reset)}");
        if (!privileged)
        {
            output.WriteLine(Color("33", "Not running as root: drive health and the OEM key check will be limited."));
        }

        if (developmentKey)
        {
            output.WriteLine(Color("33", "Using the development serial-hash key. Install /etc/shiva-rescue/hash.key for production."));
        }

        output.WriteLine();
    }

    public void Progress(CheckProgress p)
    {
        if (p.State == CheckState.Started)
        {
            return;
        }

        var mark = p.State == CheckState.Completed ? Color("32", "done") : Color("31", p.State.ToString().ToLowerInvariant());
        output.WriteLine($"{Style(Dim)}[{p.Index}/{p.Total}]{Style(Reset)} {p.Title,-32} {mark} {Style(Dim)}{p.Elapsed.TotalSeconds:0.0} s{Style(Reset)}");
    }

    public void Report(ScanReport report)
    {
        output.WriteLine();
        output.WriteLine($"{Style(Bold)}{"STATUS",-10} {"CHECK",-24} {"TARGET",-12} SUMMARY{Style(Reset)}");
        foreach (var f in report.Findings)
        {
            output.WriteLine($"{Tag(f.Status)} {f.Check,-24} {Truncate(f.Target ?? "-", 12),-12} {Redactor.Scrub(f.Summary)}");
        }

        if (report.Recommendations.Count > 0)
        {
            output.WriteLine();
            output.WriteLine($"{Style(Bold)}Recommended next steps{Style(Reset)}");
            var n = 1;
            foreach (var r in report.Recommendations)
            {
                var target = r.Target is null ? string.Empty : $" [{r.Target}]";
                output.WriteLine($"  {n++}. ({ScanJsonWriter.SafetyClassCode(r.SafetyClass)}){target} {r.Text}");
            }
        }

        var duration = (report.CompletedAt - report.StartedAt).TotalSeconds;
        output.WriteLine();
        output.WriteLine($"{Style(Dim)}{report.Findings.Count} findings in {duration.ToString("0.0", CultureInfo.InvariantCulture)} s · worst status: {ScanJsonWriter.StatusName(report.WorstStatus)}{Style(Reset)}");
    }

    public void Saved(string file) => output.WriteLine($"Report saved to {file}");

    public void Devices(IReadOnlyList<BlockDevice> disks)
    {
        output.WriteLine($"{Style(Bold)}{"DEVICE",-14} {"SIZE",-9} {"TYPE",-6} {"FS",-10} {"RO",-3} {"LABEL / MODEL"}{Style(Reset)}");
        foreach (var disk in disks)
        {
            var role = BlockDeviceReader.IsRescueMedium(disk) ? Color("36", " [rescue medium]") : string.Empty;
            output.WriteLine($"{disk.Path,-14} {StorageInventoryCheck.FormatSize(disk.SizeBytes),-9} {disk.Transport ?? "-",-6} {disk.PartitionTable ?? "-",-10} {(disk.ReadOnly ? "yes" : "no"),-3} {disk.Model ?? "-"}{role}");
            foreach (var part in disk.Children)
            {
                output.WriteLine($"  {part.Path,-12} {StorageInventoryCheck.FormatSize(part.SizeBytes),-9} {"part",-6} {part.FileSystem ?? "-",-10} {(part.ReadOnly ? "yes" : "no"),-3} {part.Label ?? string.Empty}");
            }
        }
    }

    private string Tag(FindingStatus status)
    {
        var (code, text) = status switch
        {
            FindingStatus.Pass => ("32", "PASS"),
            FindingStatus.Info => ("34", "INFO"),
            FindingStatus.Detected => ("36", "DETECTED"),
            FindingStatus.Degraded => ("33", "DEGRADED"),
            FindingStatus.Repair => ("33", "REPAIR"),
            FindingStatus.Critical => ("31;1", "CRITICAL"),
            _ => ("35", "ERROR"),
        };
        return Color(code, text.PadRight(10));
    }

    private string Color(string code, string text) => useColor ? $"\e[{code}m{text}{Reset}" : text;

    private string Style(string code) => useColor ? code : string.Empty;

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
