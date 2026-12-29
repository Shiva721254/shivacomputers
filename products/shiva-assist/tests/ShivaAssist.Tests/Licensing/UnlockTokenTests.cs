using System.Security.Cryptography;
using ShivaAssist.Core.Licensing;
using ShivaAssist.Core.Repairs;
using Xunit;

namespace ShivaAssist.Tests.Licensing;

public sealed class UnlockTokenTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private static (ECDsa Key, UnlockTokenVerifier Verifier) CreatePair()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key, new UnlockTokenVerifier(key.ExportSubjectPublicKeyInfoPem()));
    }

    private static UnlockTokenPayload SamplePayload(DateTimeOffset? expires = null, ServiceTier tier = ServiceTier.Recovery) => new()
    {
        OrderId = "ord_mollie_001",
        Tier = tier,
        IssuedAtUtc = FixedNow.AddMinutes(-5),
        ExpiresAtUtc = expires ?? FixedNow.AddDays(30),
    };

    [Fact]
    public void ValidSignedTokenPassesVerification()
    {
        var (key, verifier) = CreatePair();
        using (key)
        {
            var token = UnlockTokenVerifier.Sign(SamplePayload(), key);
            var result = verifier.Verify(token, FixedNow);
            Assert.True(result.IsValid);
            Assert.Equal("ord_mollie_001", result.Payload?.OrderId);
            Assert.Equal(ServiceTier.Recovery, result.Payload?.Tier);
        }
    }

    [Fact]
    public void TamperedPayloadIsRejected()
    {
        var (key, verifier) = CreatePair();
        using (key)
        {
            var parts = UnlockTokenVerifier.Sign(SamplePayload(), key).Split('.');
            var tampered = $"{parts[0]}.{parts[1]}A.{parts[2]}";
            var result = verifier.Verify(tampered, FixedNow);
            Assert.False(result.IsValid);
        }
    }

    [Fact]
    public void ExpiredTokenIsRejected()
    {
        var (key, verifier) = CreatePair();
        using (key)
        {
            var token = UnlockTokenVerifier.Sign(SamplePayload(FixedNow.AddSeconds(-1)), key);
            var result = verifier.Verify(token, FixedNow);
            Assert.False(result.IsValid);
            Assert.Equal(UnlockFailureReason.Expired, result.Failure);
        }
    }

    [Fact]
    public void UnconfiguredPublicKeyFailsClosed()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var token = UnlockTokenVerifier.Sign(SamplePayload(), key);
        var result = new UnlockTokenVerifier(string.Empty).Verify(token, FixedNow);
        Assert.False(result.IsValid);
        Assert.Equal(UnlockFailureReason.InvalidSignature, result.Failure);
    }

    [Fact]
    public void EntitlementStoreUnlocksAfterValidTokenAndPersists()
    {
        var path = Path.Combine(Path.GetTempPath(), $"shiva-ent-{Guid.NewGuid():N}.token");
        var (key, verifier) = CreatePair();
        using (key)
        {
            var store = new EntitlementStore(verifier, path, technicianMode: false, () => FixedNow);
            var recoveryOp = RepairCatalogue.Find(RepairCatalogue.RepairSystemFiles)!;
            var freeOp = RepairCatalogue.Find(RepairCatalogue.FlushDns)!;
            Assert.True(store.IsUnlocked(freeOp));
            Assert.False(store.IsUnlocked(recoveryOp));
            Assert.True(store.TryActivate(UnlockTokenVerifier.Sign(SamplePayload(), key)).IsValid);
            Assert.True(new EntitlementStore(verifier, path, technicianMode: false, () => FixedNow).IsUnlocked(recoveryOp));
        }
        File.Delete(path);
    }

    [Fact]
    public void UndoOperationsAreNeverPaywalled()
    {
        var undos = RepairCatalogue.All.Where(op => op.IsUndo).ToList();
        Assert.NotEmpty(undos);
        Assert.All(undos, op => Assert.Equal(ServiceTier.Free, op.RequiredTier));
        Assert.Contains(RepairCatalogue.All, op => op.RequiredTier == ServiceTier.Recovery);
    }

    [Fact]
    public void CheckoutLinkBuilderBuildsSafeHttpsUrls()
    {
        var nl = CheckoutLinkBuilder.BuildUnlockUri("nl", ServiceTier.Recovery);
        var en = CheckoutLinkBuilder.BuildUnlockUri("en", ServiceTier.Recovery);
        Assert.Equal("https://assist.shivacomputers.nl/nl/unlock?tier=recovery", nl.AbsoluteUri);
        Assert.Equal("https://assist.shivacomputers.nl/en/unlock?tier=recovery", en.AbsoluteUri);
        Assert.Throws<ArgumentException>(() => CheckoutLinkBuilder.BuildUnlockUri("en", ServiceTier.Recovery, "http://insecure.example"));
    }

    [Fact]
    public void EmbeddedDefaultPublicKeyIsValidP256Point()
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(EntitlementStore.DefaultPublicKeyPem);
        Assert.Equal(256, ecdsa.KeySize);
    }
}
