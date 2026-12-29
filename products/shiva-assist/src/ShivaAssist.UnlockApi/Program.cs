using ShivaAssist.UnlockApi.Models;
using ShivaAssist.UnlockApi.Services;

var builder = WebApplication.CreateBuilder(args);
var options = UnlockApiOptions.FromEnvironment();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<IUnlockOrderStore, InMemoryUnlockOrderStore>();
builder.Services.AddHttpClient<IMollieClient, MollieHttpClient>();
builder.Services.AddSingleton<UnlockCheckoutService>();

var app = builder.Build();

app.MapGet("/api/v1/unlock/health", (UnlockApiOptions cfg) => Results.Ok(new
{
    status = "ok",
    mollieConfigured = cfg.IsMollieConfigured,
    signingConfigured = cfg.IsSigningConfigured,
}));

app.MapPost("/api/v1/unlock/start", async (HttpRequest req, UnlockCheckoutService svc, CancellationToken ct) =>
{
    var lang = req.Query["lang"].ToString();
    var plan = req.Query["plan"].ToString();
    var started = await svc.StartCheckoutWithOrderAsync(lang, plan, ct);
    return started is null
        ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
        : Results.Ok(new { orderId = started.Value.OrderId, checkoutUrl = started.Value.CheckoutUrl });
});

app.MapPost("/api/v1/unlock/checkout", async (HttpRequest req, UnlockCheckoutService svc, CancellationToken ct) =>
{
    var form = req.HasFormContentType ? await req.ReadFormAsync(ct) : null;
    var lang = form?["lang"].ToString() ?? "en";
    var plan = form?["plan"].ToString() ?? "onetime";
    var url = await svc.StartCheckoutAsync(lang, plan, ct);
    return url is null ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable) : Results.Redirect(url);
});

app.MapPost("/api/v1/unlock/webhook", async (HttpRequest req, UnlockCheckoutService svc, CancellationToken ct) =>
{
    var form = req.HasFormContentType ? await req.ReadFormAsync(ct) : null;
    var id = form?["id"].ToString() ?? string.Empty;
    await svc.ProcessWebhookAsync(id, ct);
    return Results.Ok();
});

app.MapGet("/api/v1/unlock/status/{orderId}", (string orderId, UnlockCheckoutService svc) =>
{
    var order = svc.GetStatus(orderId);
    return order is null
        ? Results.NotFound()
        : Results.Ok(new { order.OrderId, order.Status, token = order.Status == "paid" ? order.UnlockToken : null });
});

app.Run();
