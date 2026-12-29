using System.Security.Cryptography;
using ShivaAssist.Core.Licensing;
using ShivaAssist.UnlockApi.Models;

namespace ShivaAssist.UnlockApi.Services;

/// <summary>Coordinates Mollie iDEAL checkout creation, webhook verification, and ECDSA P-256 unlock token signing.</summary>
public sealed class UnlockCheckoutService
{
    private readonly IMollieClient mollie;
    private readonly IUnlockOrderStore store;
    private readonly UnlockApiOptions options;
    private readonly Func<DateTimeOffset> clock;

    public UnlockCheckoutService(
        IMollieClient mollie,
        IUnlockOrderStore store,
        UnlockApiOptions options,
        Func<DateTimeOffset>? clock = null)
    {
        this.mollie = mollie;
        this.store = store;
        this.options = options;
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public Task<string?> StartCheckoutAsync(string language, CancellationToken ct) =>
        StartCheckoutAsync(language, "onetime", ct);

    public async Task<(string OrderId, string CheckoutUrl)?> StartCheckoutWithOrderAsync(string language, string plan, CancellationToken ct)
    {
        if (!options.IsMollieConfigured || !options.IsSigningConfigured) return null;
        var lang = string.Equals(language, "nl", StringComparison.OrdinalIgnoreCase) ? "nl" : "en";
        var (price, days, label) = ResolvePlan(plan);
        var orderId = "ord_" + Guid.NewGuid().ToString("N")[..16];
        var req = new MolliePaymentRequest(
            price,
            label,
            $"{options.PublicBaseUrl}/api/v1/unlock/status/{orderId}?lang={lang}",
            $"{options.PublicBaseUrl}/api/v1/unlock/webhook");
        var payment = await mollie.CreateIdealPaymentAsync(req, ct);
        if (string.IsNullOrWhiteSpace(payment.CheckoutUrl)) return null;
        store.Save(new UnlockOrder(orderId, payment.PaymentId, payment.Status, null, days));
        return (orderId, payment.CheckoutUrl);
    }

    public async Task<string?> StartCheckoutAsync(string language, string plan, CancellationToken ct)
    {
        var started = await StartCheckoutWithOrderAsync(language, plan, ct);
        return started?.CheckoutUrl;
    }

    public async Task<UnlockOrder?> ProcessWebhookAsync(string paymentId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(paymentId)) return null;
        var existing = store.FindByPaymentId(paymentId);
        if (existing is null) return null;
        var payment = await mollie.GetPaymentAsync(paymentId, ct);
        var token = existing.UnlockToken ?? (payment.Status == "paid" ? IssueToken(existing.OrderId, existing.ValidityDays) : null);
        var updated = existing with { Status = payment.Status, UnlockToken = token };
        store.Save(updated);
        return updated;
    }

    public UnlockOrder? GetStatus(string orderId) => store.FindByOrderId(orderId);

    private (string Price, int Days, string Label) ResolvePlan(string? plan) => (plan ?? string.Empty).ToLowerInvariant() switch
    {
        "monthly" => ("4.95", 31, "Shiva Assist Care — Monthly"),
        "yearly" => ("39.00", 365, "Shiva Assist Care — Yearly"),
        _ => (options.PriceEur, options.TokenValidityDays, "Shiva Assist Recovery — One-time"),
    };

    private string IssueToken(string orderId, int validityDays)
    {
        var now = clock();
        var payload = new UnlockTokenPayload
        {
            OrderId = orderId,
            Tier = ServiceTier.Recovery,
            IssuedAtUtc = now,
            ExpiresAtUtc = now.AddDays(validityDays),
        };
        using var key = ECDsa.Create();
        key.ImportFromPem(options.SigningPrivateKeyPem);
        return UnlockTokenVerifier.Sign(payload, key);
    }
}
