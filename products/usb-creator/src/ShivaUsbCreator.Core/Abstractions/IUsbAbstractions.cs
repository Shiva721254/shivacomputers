using ShivaUsbCreator.Core.Models;

namespace ShivaUsbCreator.Core.Abstractions;

public interface IUsbDiskEnumerator
{
    IReadOnlyList<UsbDiskInfo> ListDisks();
}

public interface ISha256Verifier
{
    string ComputeFileHash(string filePath);

    string VerifyAgainstManifest(string filePath, string manifestPath);
}

public interface IImageWriter
{
    string WriteAndVerify(
        UsbDiskInfo targetDisk,
        string isoPath,
        long isoSizeBytes,
        Action<WriteProgress>? onProgress);
}

public interface IToolsPartitionProvisioner
{
    bool ProvisionAndCopy(UsbDiskInfo targetDisk, string toolsSourceDirectory);
}
