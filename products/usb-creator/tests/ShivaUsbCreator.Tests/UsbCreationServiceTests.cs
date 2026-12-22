using ShivaUsbCreator.Core.Abstractions;
using ShivaUsbCreator.Core.Models;
using ShivaUsbCreator.Core.Services;
using Xunit;

namespace ShivaUsbCreator.Tests;

public sealed class UsbCreationServiceTests : IDisposable
{
    private const int TestIsoSize = 1024 * 1024;
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"shiva-usb-test-{Guid.NewGuid():N}");

    public UsbCreationServiceTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void Create_SucceedsWhenIsoManifestAndReadBackMatch()
    {
        string isoPath = CreateHybridIso("rescue.iso", validMbr: true);
        var verifier = new Sha256Verifier();
        string hash = verifier.ComputeFileHash(isoPath);
        string sumsPath = Path.Combine(_tempDir, "SHA256SUMS");
        File.WriteAllText(sumsPath, $"{hash}  rescue.iso\n");

        var service = BuildService(hash, toolsResult: true);
        UsbCreationResult result = service.Create(new UsbCreationRequest(isoPath, 2, sumsPath, _tempDir));

        Assert.True(result.Succeeded);
        Assert.True(result.VerifiedReadBack);
        Assert.True(result.ToolsCopied);
        Assert.Equal(hash, result.ImageSha256);
    }

    [Fact]
    public void Create_ThrowsWhenReadBackHashMismatches()
    {
        string isoPath = CreateHybridIso("rescue.iso", validMbr: true);
        var service = BuildService("0000000000000000000000000000000000000000000000000000000000000000", toolsResult: false);
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => service.Create(new UsbCreationRequest(isoPath, 2, null, null)));
        Assert.Contains("Read-back verification failed", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateAndGetSize_RejectsIsoWithoutHybridMbrSignature()
    {
        string isoPath = CreateHybridIso("plain.iso", validMbr: false);
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => IsoHybridValidator.ValidateAndGetSize(isoPath));
        Assert.Contains("0x55 0xAA", ex.Message, StringComparison.Ordinal);
    }

    private string CreateHybridIso(string name, bool validMbr)
    {
        string path = Path.Combine(_tempDir, name);
        byte[] bytes = new byte[TestIsoSize];
        if (validMbr)
        {
            bytes[510] = 0x55;
            bytes[511] = 0xAA;
        }

        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static UsbCreationService BuildService(string readBackHash, bool toolsResult)
    {
        var disk = new UsbDiskInfo(2, "Test USB", 8L * 1024 * 1024 * 1024, true, false, ['E']);
        return new UsbCreationService(
            new FakeDiskEnumerator([disk]),
            new Sha256Verifier(),
            new FakeImageWriter(readBackHash),
            new FakeToolsProvisioner(toolsResult));
    }

    private sealed class FakeDiskEnumerator(IReadOnlyList<UsbDiskInfo> disks) : IUsbDiskEnumerator
    {
        public IReadOnlyList<UsbDiskInfo> ListDisks() => disks;
    }

    private sealed class FakeImageWriter(string returnedHash) : IImageWriter
    {
        public string WriteAndVerify(UsbDiskInfo targetDisk, string isoPath, long isoSizeBytes, Action<WriteProgress>? onProgress) => returnedHash;
    }

    private sealed class FakeToolsProvisioner(bool result) : IToolsPartitionProvisioner
    {
        public bool ProvisionAndCopy(UsbDiskInfo targetDisk, string toolsSourceDirectory) => result;
    }
}
