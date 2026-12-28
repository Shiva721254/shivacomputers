using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ShivaAssist.UnlockApi.Models;

namespace ShivaAssist.UnlockApi.Services;

/// <summary>Calls Mollie Payments REST API v2 using built-in HttpClient (zero external NuGet packages).</summary>
public sealed class MollieHttpClient : IMollieClient
{
    private const string PaymentsEndpoint = "https://api.mollie.com/v2/payments";
    private readonly HttpClient http;
    private readonly string apiKey;

    public MollieHttpClient(HttpClient http, UnlockApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(options);
        this.http = http;
        apiKey = options.MollieApiKey;
    }

    public async Task<MolliePaymentInfo> CreateIdealPaymentAsync(MolliePaymentRequest request, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new
        {
            amount = new { currency = "EUR", value = request.AmountEur },
            description = request.Description,
            redirectUrl = request.RedirectUrl,
            webhookUrl = request.WebhookUrl,
            method = "ideal",
        });
        using var message = BuildRequest(HttpMethod.Post, PaymentsEndpoint, body);
        return await SendAndParseAsync(message, ct);
    }

    public async Task<MolliePaymentInfo> GetPaymentAsync(string paymentId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(paymentId);
        using var message = BuildRequest(HttpMethod.Get, $"{PaymentsEndpoint}/{Uri.EscapeDataString(paymentId)}", null);
        return await SendAndParseAsync(message, ct);
    }

    private HttpRequestMessage BuildRequest(HttpMethod method, string url, string? json)
    {
        var msg = new HttpRequestMessage(method, url);
        msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        if (json is not null) msg.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return msg;
    }

    private async Task<MolliePaymentInfo> SendAndParseAsync(HttpRequestMessage message, CancellationToken ct)
    {
        using var response = await http.SendAsync(message, ct);
        response.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return ParsePayment(doc.RootElement);
    }

    private static MolliePaymentInfo ParsePayment(JsonElement root)
    {
        var id = root.GetProperty("id").GetString() ?? throw new InvalidOperationException("Missing payment id.");
        var status = root.GetProperty("status").GetString() ?? "open";
        string? checkout = null;
        if (root.TryGetProperty("_links", out var links) && links.TryGetProperty("checkout", out var c))
            checkout = c.GetProperty("href").GetString();
        return new MolliePaymentInfo(id, status, checkout);
    }
}
