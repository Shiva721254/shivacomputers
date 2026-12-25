using System.Globalization;
using System.Security.Principal;
using ShivaUsbCreator.Cli.Platform;
using ShivaUsbCreator.Core.Localization;
using ShivaUsbCreator.Core.Models;
using ShivaUsbCreator.Core.Services;

namespace ShivaUsbCreator.Cli;

internal static class Program
{
    private const double BytesPerGiB = 1024d * 1024d * 1024d;

    public static int Main(string[] args)
    {
        CliOptions options = CliOptions.Parse(args);
        Console.WriteLine(Catalog.Get("app.title", options.Language));

        try
        {
            return Dispatch(options);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"{Catalog.Get("error.prefix", options.Language)} {ex.Message}");
            return 1;
        }
    }

    private static int Dispatch(CliOptions options) =>
        options.Command switch
        {
            "list" => RunList(options.Language),
            "verify" => RunVerify(options),
            "create" => RunCreate(options),
            _ => PrintUsage(options.Language)
        };

    private static int PrintUsage(string lang)
    {
        Console.WriteLine(Catalog.Get("usage.summary", lang));
        Console.WriteLine("  list   [--lang en|nl]");
        Console.WriteLine("  verify --iso <path> [--sums <SHA256SUMS>] [--lang en|nl]");
        Console.WriteLine("  create --iso <path> --disk <N> [--sums <SHA256SUMS>] [--tools <ShivaAssistDir>] [--lang en|nl]");
        return 0;
    }

    private static int RunList(string lang)
    {
        var enumerator = new WindowsUsbDiskEnumerator();
        List<UsbDiskInfo> usbDisks = enumerator.ListDisks().Where(d => d.IsRemovableUsb && !d.IsSystemOrBootDisk).ToList();
        if (usbDisks.Count == 0)
        {
            Console.WriteLine(Catalog.Get("list.none", lang));
            return 0;
        }

        Console.WriteLine(Catalog.Get("list.header", lang));
        foreach (UsbDiskInfo disk in usbDisks)
        {
            double gb = disk.SizeBytes / BytesPerGiB;
            string letters = disk.DriveLetters.Count > 0 ? string.Join(", ", disk.DriveLetters.Select(c => $"{c}:")) : "-";
            Console.WriteLine($"  Disk {disk.DiskNumber} | {disk.Model} | {gb:F1} GiB | Drives: {letters}");
        }

        return 0;
    }

    private static int RunVerify(CliOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.IsoPath))
        {
            return PrintUsage(options.Language);
        }

        long size = IsoHybridValidator.ValidateAndGetSize(options.IsoPath);
        var verifier = new Sha256Verifier();
        string hash = string.IsNullOrWhiteSpace(options.Sha256SumsPath)
            ? verifier.ComputeFileHash(options.IsoPath)
            : verifier.VerifyAgainstManifest(options.IsoPath, options.Sha256SumsPath);
        Console.WriteLine($"{Catalog.Get("verify.ok", options.Language)} ({size / (1024d * 1024d):F1} MiB, SHA-256: {hash})");
        return 0;
    }

    private static int RunCreate(CliOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.IsoPath) || options.DiskNumber is null)
        {
            return PrintUsage(options.Language);
        }

        if (!IsAdministrator())
        {
            Console.Error.WriteLine(Catalog.Get("create.admin_required", options.Language));
            return 1;
        }

        return ExecuteCreate(options, options.IsoPath, options.DiskNumber.Value);
    }

    private static int ExecuteCreate(CliOptions options, string isoPath, int diskNumber)
    {
        var enumerator = new WindowsUsbDiskEnumerator();
        UsbDiskInfo target = enumerator.ListDisks().FirstOrDefault(d => d.DiskNumber == diskNumber)
            ?? throw new InvalidOperationException($"USB Disk {diskNumber} not found.");
        if (!ConfirmErase(target, options.Language))
        {
            Console.WriteLine(Catalog.Get("create.cancelled", options.Language));
            return 1;
        }

        var service = new UsbCreationService(enumerator, new Sha256Verifier(), new WindowsRawImageWriter(), new WindowsToolsPartitionProvisioner());
        UsbCreationResult result = service.Create(new UsbCreationRequest(isoPath, target.DiskNumber, options.Sha256SumsPath, options.ToolsDirectory), ReportProgress);
        PrintCreateResult(result, options.Language);
        return 0;
    }

    private static void PrintCreateResult(UsbCreationResult result, string lang)
    {
        Console.WriteLine();
        Console.WriteLine(Catalog.Get("create.done", lang));
        if (result.ToolsCopied)
        {
            Console.WriteLine(Catalog.Get("create.tools_added", lang));
        }
    }

    private static bool ConfirmErase(UsbDiskInfo disk, string lang)
    {
        string prompt = string.Format(CultureInfo.InvariantCulture, Catalog.Get("create.confirm_prompt", lang), disk.DiskNumber, disk.Model);
        Console.WriteLine(prompt);
        Console.Write("> ");
        string? typed = Console.ReadLine();
        return string.Equals(typed?.Trim(), $"ERASE DISK {disk.DiskNumber}", StringComparison.Ordinal);
    }

    private static void ReportProgress(WriteProgress progress)
    {
        double pct = progress.TotalBytes > 0 ? (progress.BytesProcessed * 100.0) / progress.TotalBytes : 0;
        Console.Write($"\r  [{progress.Phase}] {pct:F1}% ({progress.BytesProcessed / (1024d * 1024d):F0} / {progress.TotalBytes / (1024d * 1024d):F0} MiB)");
    }

    private static bool IsAdministrator()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
