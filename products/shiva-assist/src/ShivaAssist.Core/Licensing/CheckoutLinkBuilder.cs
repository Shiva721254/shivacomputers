namespace ShivaAssist.Core.Licensing;

/// <summary>Builds safe HTTPS checkout URLs for unlocking extra Shiva Assist repair services (Mollie iDEAL).</summary>
public static class CheckoutLinkBuilder
{
    public const string DefaultOrigin = "https://assist.shivacomputers.nl";

    public static Uri BuildUnlockUri(string language, ServiceTier tier, string origin = DefaultOrigin)
    {
        var baseUri = ValidateOrigin(origin);
        var lang = string.Equals(language, "nl", StringComparison.OrdinalIgnoreCase) ? "nl" : "en";
        var tierParam = tier == ServiceTier.Recovery ? "recovery" : "free";
        return new Uri(baseUri, $"/{lang}/unlock?tier={tierParam}");
    }

    private static Uri ValidateOrigin(string origin)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException("Checkout origin must be a clean absolute HTTPS URL.", nameof(origin));
        }
        return uri;
    }
}
