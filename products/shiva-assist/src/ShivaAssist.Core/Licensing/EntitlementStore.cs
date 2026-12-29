using ShivaAssist.Core.Repairs;

namespace ShivaAssist.Core.Licensing;

/// <summary>
/// Manages local signed unlock tokens and evaluates repair entitlements.
/// Tampered or expired token files fail closed back to <see cref="ServiceTier.Free"/>.
/// </summary>
public sealed class EntitlementStore : IServiceEntitlement
{
    public const string DefaultPublicKeyPem =
        "-----BEGIN PUBLIC KEY-----\n" +
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEHdrppBCEXSGbjUXhXgN5AjHAAO3Q\n" +
        "xAydIgKAHu/mM4LL6vlgrF4vnZZjRfCbla5HqVjiOC0H7/opNOvCgMoySQ==\n" +
        "-----END PUBLIC KEY-----";

    private readonly UnlockTokenVerifier verifier;
    private readonly string tokenPath;
    private readonly Func<DateTimeOffset> clock;

    public static EntitlementStore CreateDefault(bool technicianMode = false)
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Shiva Assist");
        var path = Path.Combine(folder, "entitlement.token");
        return new EntitlementStore(new UnlockTokenVerifier(DefaultPublicKeyPem), path, technicianMode);
    }

    public EntitlementStore(
        UnlockTokenVerifier verifier,
        string tokenPath,
        bool technicianMode = false,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenPath);
        this.verifier = verifier;
        this.tokenPath = tokenPath;
        IsTechnicianMode = technicianMode;
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        LoadStoredToken();
    }

    public bool IsTechnicianMode { get; }

    public UnlockTokenPayload? ActivePayload { get; private set; }

    public ServiceTier ActiveTier =>
        IsTechnicianMode || ActivePayload is not null ? ServiceTier.Recovery : ServiceTier.Free;

    public bool IsUnlocked(RepairOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (operation.RequiredTier == ServiceTier.Free || IsTechnicianMode) return true;
        return ActivePayload is not null && ActivePayload.ExpiresAtUtc > clock();
    }

    public UnlockValidationResult TryActivate(string? token)
    {
        var result = verifier.Verify(token, clock());
        if (!result.IsValid || result.Payload is null) return result;
        SaveToken(token!.Trim());
        ActivePayload = result.Payload;
        return result;
    }

    private void LoadStoredToken()
    {
        if (!File.Exists(tokenPath)) return;
        try
        {
            var raw = File.ReadAllText(tokenPath).Trim();
            var result = verifier.Verify(raw, clock());
            ActivePayload = result.IsValid ? result.Payload : null;
        }
        catch (IOException)
        {
            ActivePayload = null;
        }
    }

    private void SaveToken(string token)
    {
        var directory = Path.GetDirectoryName(tokenPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temp = tokenPath + ".tmp";
        File.WriteAllText(temp, token);
        File.Move(temp, tokenPath, overwrite: true);
    }
}
