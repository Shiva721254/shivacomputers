using System.Security.Cryptography;
using System.Text;

namespace ShivaRescue.Application.Security;

/// <summary>
/// Turns a device serial number into a keyed hash, so job records can recognise the same disk
/// without storing its serial (data minimisation, development plan section 10).
/// </summary>
public sealed class SerialHasher
{
    private readonly byte[] _key;

    /// <param name="key">Installation secret, at least 16 bytes. Keep it outside the Git repository.</param>
    public SerialHasher(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length < 16)
        {
            throw new ArgumentException("The hash key must be at least 16 bytes.", nameof(key));
        }

        _key = key.ToArray();
    }

    /// <summary>Returns <c>hmac:</c> plus 16 hex characters, or null when there is no usable serial.</summary>
    public string? Hash(string? serial)
    {
        var normalized = serial?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(normalized) || normalized is "0" or "NONE" or "DEFAULT STRING" or "TO BE FILLED BY O.E.M.")
        {
            return null;
        }

        var mac = HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(normalized));
        return "hmac:" + Convert.ToHexStringLower(mac.AsSpan(0, 8));
    }
}
