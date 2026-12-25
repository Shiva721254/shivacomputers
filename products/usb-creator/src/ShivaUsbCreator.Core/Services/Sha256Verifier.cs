using System.Security.Cryptography;
using ShivaUsbCreator.Core.Abstractions;

namespace ShivaUsbCreator.Core.Services;

public sealed class Sha256Verifier : ISha256Verifier
{
    public string ComputeFileHash(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        using FileStream stream = File.OpenRead(filePath);
        byte[] hashBytes = SHA256.HashData(stream);
        return Convert.ToHexStringLower(hashBytes);
    }

    public string VerifyAgainstManifest(string filePath, string manifestPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
        string manifestContent = File.ReadAllText(manifestPath);
        IReadOnlyDictionary<string, string> entries = Sha256SumsParser.Parse(manifestContent);
        string targetName = Path.GetFileName(filePath);

        if (!entries.TryGetValue(targetName, out string? expectedHash))
        {
            throw new InvalidOperationException($"Manifest does not contain an entry for '{targetName}'.");
        }

        string actualHash = ComputeFileHash(filePath);
        if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"SHA-256 mismatch for '{targetName}': expected {expectedHash}, got {actualHash}.");
        }

        return actualHash;
    }
}
