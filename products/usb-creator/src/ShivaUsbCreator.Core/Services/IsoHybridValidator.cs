namespace ShivaUsbCreator.Core.Services;

public static class IsoHybridValidator
{
    private const int MbrSectorSize = 512;
    private const long MinimumIsoBytes = 1024 * 1024;
    private const byte MbrSigByte0 = 0x55;
    private const byte MbrSigByte1 = 0xAA;

    public static long ValidateAndGetSize(string isoPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isoPath);
        if (!File.Exists(isoPath))
        {
            throw new FileNotFoundException("ISO file not found.", isoPath);
        }

        using FileStream stream = File.OpenRead(isoPath);
        if (stream.Length < MinimumIsoBytes)
        {
            throw new InvalidOperationException("ISO file is smaller than 1 MiB and cannot be a valid bootable image.");
        }

        EnsureHybridMbrSignature(stream);
        return stream.Length;
    }

    private static void EnsureHybridMbrSignature(Stream stream)
    {
        Span<byte> header = stackalloc byte[MbrSectorSize];
        stream.ReadExactly(header);

        if (header[510] != MbrSigByte0 || header[511] != MbrSigByte1)
        {
            throw new InvalidOperationException(
                "ISO does not contain a hybrid MBR boot signature (0x55 0xAA) and cannot be raw-written to USB.");
        }
    }
}
