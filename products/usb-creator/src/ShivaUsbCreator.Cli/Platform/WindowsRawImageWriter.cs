using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using ShivaUsbCreator.Core.Abstractions;
using ShivaUsbCreator.Core.Models;
using ShivaUsbCreator.Core.Services;

namespace ShivaUsbCreator.Cli.Platform;

internal sealed class WindowsRawImageWriter : IImageWriter
{
    private const int ChunkSize = 1024 * 1024;
    private const int SectorSize = 512;

    public string WriteAndVerify(
        UsbDiskInfo targetDisk,
        string isoPath,
        long isoSizeBytes,
        Action<WriteProgress>? onProgress)
    {
        UsbSafetyGuard.EnsureSafeTarget(targetDisk, isoSizeBytes);
        List<SafeFileHandle> lockedVolumes = LockAndDismountVolumes(targetDisk.DriveLetters);

        try
        {
            string devicePath = $@"\\.\PhysicalDrive{targetDisk.DiskNumber}";
            WriteRawImage(devicePath, isoPath, isoSizeBytes, onProgress);
            return ReadBackSha256(devicePath, isoSizeBytes, onProgress);
        }
        finally
        {
            DisposeHandles(lockedVolumes);
        }
    }

    private static void WriteRawImage(string devicePath, string isoPath, long isoSizeBytes, Action<WriteProgress>? onProgress)
    {
        using SafeFileHandle handle = OpenDevice(devicePath, Win32Native.GenericRead | Win32Native.GenericWrite);
        using var diskStream = new FileStream(handle, FileAccess.Write, ChunkSize, false);
        using FileStream isoStream = File.OpenRead(isoPath);
        CopyAlignedChunks(isoStream, diskStream, isoSizeBytes, onProgress);
        diskStream.Flush();
        Win32Native.FlushFileBuffers(handle);
        Win32Native.DeviceIoControl(handle, Win32Native.IoctlDiskUpdateProperties, 0, 0, 0, 0, out _, 0);
    }

    private static void CopyAlignedChunks(Stream source, Stream target, long totalBytes, Action<WriteProgress>? onProgress)
    {
        byte[] buffer = new byte[ChunkSize];
        long written = 0;

        while (written < totalBytes)
        {
            int read = ReadFullChunk(source, buffer);
            if (read == 0)
            {
                break;
            }

            int aligned = AlignToSector(read);
            Array.Clear(buffer, read, aligned - read);
            target.Write(buffer, 0, aligned);
            written += read;
            onProgress?.Invoke(new WriteProgress("write", written, totalBytes));
        }
    }

    private static string ReadBackSha256(string devicePath, long isoSizeBytes, Action<WriteProgress>? onProgress)
    {
        using SafeFileHandle handle = OpenDevice(devicePath, Win32Native.GenericRead);
        using var diskStream = new FileStream(handle, FileAccess.Read, ChunkSize, false);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        HashStreamBytes(diskStream, hasher, isoSizeBytes, onProgress);
        return Convert.ToHexStringLower(hasher.GetHashAndReset());
    }

    private static void HashStreamBytes(Stream stream, IncrementalHash hasher, long totalBytes, Action<WriteProgress>? onProgress)
    {
        byte[] buffer = new byte[ChunkSize];
        long verified = 0;

        while (verified < totalBytes)
        {
            int toRead = (int)Math.Min(ChunkSize, totalBytes - verified);
            int read = stream.Read(buffer, 0, toRead);
            if (read == 0)
            {
                throw new IOException("Unexpected end of USB disk during SHA-256 read-back verification.");
            }

            hasher.AppendData(buffer, 0, read);
            verified += read;
            onProgress?.Invoke(new WriteProgress("verify", verified, totalBytes));
        }
    }

    private static SafeFileHandle OpenDevice(string devicePath, uint access)
    {
        SafeFileHandle handle = Win32Native.CreateFile(
            devicePath,
            access,
            Win32Native.FileShareRead | Win32Native.FileShareWrite,
            0,
            Win32Native.OpenExisting,
            Win32Native.FileFlagWriteThrough,
            0);

        if (handle.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Failed to open '{devicePath}'.");
        }

        return handle;
    }

    private static List<SafeFileHandle> LockAndDismountVolumes(IReadOnlyList<char> driveLetters)
    {
        var handles = new List<SafeFileHandle>();
        foreach (char letter in driveLetters)
        {
            SafeFileHandle vol = OpenDevice($@"\\.\{letter}:", Win32Native.GenericRead | Win32Native.GenericWrite);
            Win32Native.DeviceIoControl(vol, Win32Native.FsctlLockVolume, 0, 0, 0, 0, out _, 0);
            Win32Native.DeviceIoControl(vol, Win32Native.FsctlDismountVolume, 0, 0, 0, 0, out _, 0);
            handles.Add(vol);
        }

        return handles;
    }

    private static int ReadFullChunk(Stream stream, byte[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int n = stream.Read(buffer, total, buffer.Length - total);
            if (n == 0)
            {
                break;
            }

            total += n;
        }

        return total;
    }

    private static int AlignToSector(int length) => ((length + SectorSize - 1) / SectorSize) * SectorSize;

    private static void DisposeHandles(List<SafeFileHandle> handles)
    {
        foreach (SafeFileHandle handle in handles)
        {
            handle.Dispose();
        }
    }
}
