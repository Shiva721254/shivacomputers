namespace ShivaAssist.UnlockApi.Models;

public sealed record UnlockApiOptions(
    string MollieApiKey,
    string SigningPrivateKeyPem,
    string PriceEur,
    string PublicBaseUrl,
    int TokenValidityDays)
{
    public bool IsMollieConfigured => !string.IsNullOrWhiteSpace(MollieApiKey);

    public bool IsSigningConfigured => !string.IsNullOrWhiteSpace(SigningPrivateKeyPem);

    public static UnlockApiOptions FromEnvironment() => new(
        Environment.GetEnvironmentVariable("MOLLIE_API_KEY") ?? string.Empty,
        Environment.GetEnvironmentVariable("UNLOCK_SIGNING_PRIVATE_KEY_PEM") ?? string.Empty,
        Environment.GetEnvironmentVariable("UNLOCK_PRICE_EUR") ?? "19.00",
        (Environment.GetEnvironmentVariable("UNLOCK_PUBLIC_BASE_URL") ?? "https://assist.shivacomputers.nl").TrimEnd('/'),
        int.TryParse(Environment.GetEnvironmentVariable("UNLOCK_TOKEN_DAYS"), out var days) && days > 0 ? days : 30);
}

public sealed record MolliePaymentRequest(
    string AmountEur,
    string Description,
    string RedirectUrl,
    string WebhookUrl);

public sealed record MolliePaymentInfo(
    string PaymentId,
    string Status,
    string? CheckoutUrl);

public sealed record UnlockOrder(
    string OrderId,
    string PaymentId,
    string Status,
    string? UnlockToken,
    int ValidityDays = 30);
