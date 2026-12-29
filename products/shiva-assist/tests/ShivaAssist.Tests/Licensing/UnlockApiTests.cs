using System.Security.Cryptography;
using ShivaAssist.Core.Licensing;
using ShivaAssist.UnlockApi.Models;
using ShivaAssist.UnlockApi.Services;
using Xunit;

namespace ShivaAssist.Tests.Licensing;

public sealed class UnlockApiTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    private sealed class FakeMollieClient(string statusOnGet) : IMollieClient
    {
        public Task<MolliePaymentInfo> CreateIdealPaymentAsync(MolliePaymentRequest request, CancellationToken ct) =>
            Task.FromResult(new MolliePaymentInfo("tr_test_123", "open", "https://www.mollie.com/checkout/select-method/test"));

        public Task<MolliePaymentInfo> GetPaymentAsync(string paymentId, CancellationToken ct) =>
            Task.FromResult(new MolliePaymentInfo(paymentId, statusOnGet, null));
    }

    private static (UnlockCheckoutService Service, UnlockTokenVerifier Verifier, ECDsa Key) CreateHarness(string statusOnGet)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var options = new UnlockApiOptions("test_key", key.ExportPkcs8PrivateKeyPem(), "19.00", "https://assist.shivacomputers.nl", 30);
        var service = new UnlockCheckoutService(new FakeMollieClient(statusOnGet), new InMemoryUnlockOrderStore(), options, () => FixedNow);
        return (service, new UnlockTokenVerifier(key.ExportSubjectPublicKeyInfoPem()), key);
    }

    [Fact]
    public async Task PaidWebhookIssuesOfflineVerifiableUnlockToken()
    {
        var (service, verifier, key) = CreateHarness("paid");
        using (key)
        {
            var checkoutUrl = await service.StartCheckoutAsync("nl", CancellationToken.None);
            Assert.Equal("https://www.mollie.com/checkout/select-method/test", checkoutUrl);
            var updated = await service.ProcessWebhookAsync("tr_test_123", CancellationToken.None);
            Assert.NotNull(updated?.UnlockToken);
            var check = verifier.Verify(updated.UnlockToken, FixedNow.AddHours(1));
            Assert.True(check.IsValid);
            Assert.Equal(ServiceTier.Recovery, check.Payload?.Tier);
        }
    }

    [Fact]
    public async Task PendingWebhookDoesNotIssueUnlockToken()
    {
        var (service, _, key) = CreateHarness("open");
        using (key)
        {
            await service.StartCheckoutAsync("en", CancellationToken.None);
            var updated = await service.ProcessWebhookAsync("tr_test_123", CancellationToken.None);
            Assert.NotNull(updated);
            Assert.Null(updated.UnlockToken);
        }
    }

    [Fact]
    public async Task YearlyPlanIssues365DayToken()
    {
        var (service, verifier, key) = CreateHarness("paid");
        using (key)
        {
            await service.StartCheckoutAsync("en", "yearly", CancellationToken.None);
            var updated = await service.ProcessWebhookAsync("tr_test_123", CancellationToken.None);
            var check = verifier.Verify(updated?.UnlockToken, FixedNow.AddDays(364));
            Assert.True(check.IsValid);
        }
    }

    [Fact]
    public async Task UnconfiguredMollieFailsClosed()
    {
        var options = new UnlockApiOptions(string.Empty, string.Empty, "19.00", "https://assist.shivacomputers.nl", 30);
        var service = new UnlockCheckoutService(new FakeMollieClient("paid"), new InMemoryUnlockOrderStore(), options);
        var url = await service.StartCheckoutAsync("en", CancellationToken.None);
        Assert.Null(url);
    }
}
