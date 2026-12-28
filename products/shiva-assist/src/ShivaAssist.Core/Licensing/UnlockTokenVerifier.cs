using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShivaAssist.Core.Licensing;

/// <summary>
/// Offline ECDSA P-256 verifier for Shiva Assist unlock tokens (<c>SHIVA-1.&lt;payload&gt;.&lt;sig&gt;</c>).
/// Uses only .NET BCL cryptography (zero external packages).
/// </summary>
public sealed class UnlockTokenVerifier
{
    public const string TokenPrefix = "SHIVA-1";
    private const int MaxTokenLength = 2048;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly string publicKeyPem;

    public UnlockTokenVerifier(string publicKeyPem)
    {
        this.publicKeyPem = publicKeyPem ?? string.Empty;
    }

    public UnlockValidationResult Verify(string? token, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(token)) return UnlockValidationResult.Fail(UnlockFailureReason.Empty);
        var trimmed = token.Trim();
        if (trimmed.Length > MaxTokenLength) return UnlockValidationResult.Fail(UnlockFailureReason.Malformed);
        if (!TrySplit(trimmed, out var payloadBytes, out var sigBytes, out var signingInput))
            return UnlockValidationResult.Fail(UnlockFailureReason.Malformed);
        if (!VerifySignature(signingInput, sigBytes))
            return UnlockValidationResult.Fail(UnlockFailureReason.InvalidSignature);
        return ValidatePayload(payloadBytes, nowUtc);
    }

    public static string Sign(UnlockTokenPayload payload, ECDsa privateKey)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(privateKey);
        var payloadPart = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions));
        var signingInput = Encoding.ASCII.GetBytes($"{TokenPrefix}.{payloadPart}");
        var sigBytes = privateKey.SignData(signingInput, HashAlgorithmName.SHA256);
        return $"{TokenPrefix}.{payloadPart}.{Base64UrlEncode(sigBytes)}";
    }

    private bool VerifySignature(byte[] signingInput, byte[] signature)
    {
        if (string.IsNullOrWhiteSpace(publicKeyPem)) return false;
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(publicKeyPem);
        return ecdsa.VerifyData(signingInput, signature, HashAlgorithmName.SHA256);
    }

    private static UnlockValidationResult ValidatePayload(byte[] payloadBytes, DateTimeOffset nowUtc)
    {
        UnlockTokenPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<UnlockTokenPayload>(payloadBytes, JsonOptions);
        }
        catch (JsonException)
        {
            return UnlockValidationResult.Fail(UnlockFailureReason.Malformed);
        }
        if (payload is null || string.IsNullOrWhiteSpace(payload.OrderId))
            return UnlockValidationResult.Fail(UnlockFailureReason.Malformed);
        if (payload.Tier != ServiceTier.Recovery)
            return UnlockValidationResult.Fail(UnlockFailureReason.UnsupportedTier);
        return payload.ExpiresAtUtc <= nowUtc
            ? UnlockValidationResult.Fail(UnlockFailureReason.Expired)
            : UnlockValidationResult.Ok(payload);
    }

    private static bool TrySplit(string token, out byte[] payload, out byte[] sig, out byte[] signingInput)
    {
        payload = [];
        sig = [];
        signingInput = [];
        var parts = token.Split('.');
        if (parts.Length != 3 || !string.Equals(parts[0], TokenPrefix, StringComparison.Ordinal)) return false;
        if (!TryBase64UrlDecode(parts[1], out payload) || !TryBase64UrlDecode(parts[2], out sig)) return false;
        signingInput = Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}");
        return true;
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static bool TryBase64UrlDecode(string value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value)) return false;
        var padded = value.Replace('-', '+').Replace('_', '/');
        var mod = padded.Length % 4;
        if (mod == 1) return false;
        if (mod > 0) padded += new string('=', 4 - mod);
        try
        {
            bytes = Convert.FromBase64String(padded);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
