using ShivaUsbCreator.Core.Abstractions;
using ShivaUsbCreator.Core.Models;

namespace ShivaUsbCreator.Core.Services;

public sealed class UsbCreationService(
    IUsbDiskEnumerator diskEnumerator,
    ISha256Verifier sha256Verifier,
    IImageWriter imageWriter,
    IToolsPartitionProvisioner toolsProvisioner)
{
    public UsbCreationResult Create(UsbCreationRequest request, Action<WriteProgress>? onProgress = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        long isoSize = IsoHybridValidator.ValidateAndGetSize(request.IsoPath);
        string expectedHash = ComputeOrVerifyIsoHash(request);
        UsbDiskInfo targetDisk = FindAndValidateTargetDisk(request.TargetDiskNumber, isoSize);
        string readBackHash = imageWriter.WriteAndVerify(targetDisk, request.IsoPath, isoSize, onProgress);

        if (!string.Equals(expectedHash, readBackHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Read-back verification failed: ISO SHA-256 {expectedHash} != USB SHA-256 {readBackHash}.");
        }

        bool toolsCopied = CopyOptionalTools(targetDisk, request.ToolsSourceDirectory);
        return new UsbCreationResult(true, expectedHash, isoSize, true, toolsCopied, "USB created and verified.");
    }

    private string ComputeOrVerifyIsoHash(UsbCreationRequest request) =>
        string.IsNullOrWhiteSpace(request.Sha256SumsPath)
            ? sha256Verifier.ComputeFileHash(request.IsoPath)
            : sha256Verifier.VerifyAgainstManifest(request.IsoPath, request.Sha256SumsPath);

    private UsbDiskInfo FindAndValidateTargetDisk(int diskNumber, long isoSize)
    {
        UsbDiskInfo? disk = diskEnumerator.ListDisks().FirstOrDefault(d => d.DiskNumber == diskNumber);
        if (disk is null)
        {
            throw new InvalidOperationException($"USB Disk {diskNumber} was not found.");
        }

        UsbSafetyGuard.EnsureSafeTarget(disk, isoSize);
        return disk;
    }

    private bool CopyOptionalTools(UsbDiskInfo targetDisk, string? toolsSourceDirectory)
    {
        if (string.IsNullOrWhiteSpace(toolsSourceDirectory))
        {
            return false;
        }

        return toolsProvisioner.ProvisionAndCopy(targetDisk, toolsSourceDirectory);
    }
}
