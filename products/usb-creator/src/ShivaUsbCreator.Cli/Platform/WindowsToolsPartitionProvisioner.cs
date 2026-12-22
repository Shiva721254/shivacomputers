using ShivaUsbCreator.Core.Abstractions;
using ShivaUsbCreator.Core.Models;
using ShivaUsbCreator.Core.Services;

namespace ShivaUsbCreator.Cli.Platform;

internal sealed class WindowsToolsPartitionProvisioner : IToolsPartitionProvisioner
{
    private const long MinimumToolsPartitionBytes = 128L * 1024 * 1024;
    private const string ToolsLabel = "SHIVA-TOOLS";

    public bool ProvisionAndCopy(UsbDiskInfo targetDisk, string toolsSourceDirectory)
    {
        UsbSafetyGuard.EnsureSafeTarget(targetDisk, MinimumToolsPartitionBytes);
        if (!Directory.Exists(toolsSourceDirectory))
        {
            throw new DirectoryNotFoundException($"Tools directory not found: '{toolsSourceDirectory}'.");
        }

        string driveLetter = CreateToolsPartition(targetDisk.DiskNumber);
        if (string.IsNullOrWhiteSpace(driveLetter))
        {
            return false;
        }

        CopyTechnicianFiles(toolsSourceDirectory, Path.Combine($"{driveLetter}:\\", "ShivaAssist"));
        return true;
    }

    private static string CreateToolsPartition(int diskNumber)
    {
        string script =
            $"$d = Get-Disk -Number {diskNumber}; " +
            "if ($d.BusType -ne 'USB' -or $d.IsSystem -or $d.IsBoot) { throw 'Refusing non-USB or system disk.' }; " +
            "Update-Disk -Number $d.Number; " +
            $"if ($d.LargestFreeExtent -lt {MinimumToolsPartitionBytes}) {{ return '' }}; " +
            "$p = New-Partition -DiskNumber $d.Number -UseMaximumSize -AssignDriveLetter; " +
            $"Format-Volume -Partition $p -FileSystem exFAT -NewFileSystemLabel '{ToolsLabel}' -Confirm:$false | Out-Null; " +
            "Write-Output $p.DriveLetter";

        return WindowsUsbDiskEnumerator.RunPowerShell(script).Trim();
    }

    private static void CopyTechnicianFiles(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        string[] allowedFiles = ["ShivaAssist.exe", "SHA256SUMS.txt"];

        foreach (string fileName in allowedFiles)
        {
            string sourcePath = Path.Combine(sourceDir, fileName);
            if (File.Exists(sourcePath))
            {
                File.Copy(sourcePath, Path.Combine(destinationDir, fileName), overwrite: true);
            }
        }
    }
}
