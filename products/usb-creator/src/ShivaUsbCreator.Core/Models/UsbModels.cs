namespace ShivaUsbCreator.Core.Models;

public sealed record UsbDiskInfo(
    int DiskNumber,
    string Model,
    long SizeBytes,
    bool IsRemovableUsb,
    bool IsSystemOrBootDisk,
    IReadOnlyList<char> DriveLetters);

public sealed record UsbCreationRequest(
    string IsoPath,
    int TargetDiskNumber,
    string? Sha256SumsPath,
    string? ToolsSourceDirectory);

public sealed record UsbCreationResult(
    bool Succeeded,
    string ImageSha256,
    long BytesWritten,
    bool VerifiedReadBack,
    bool ToolsCopied,
    string Message);

public sealed record WriteProgress(
    string Phase,
    long BytesProcessed,
    long TotalBytes);
