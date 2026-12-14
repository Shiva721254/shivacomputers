using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Api;

namespace Shiva.DevOps.Tests;

/// <summary>SSH-tunnel access: only requests addressed to localhost are treated as HTTPS, and only when enabled.</summary>
public sealed class LocalhostTunnelTests
{
    private static async Task<string> SchemeAfterAsync(bool enabled, string host)
    {
        var app = new ApplicationBuilder(new ServiceCollection().BuildServiceProvider());
        var seen = string.Empty;
        app.UseLocalhostTunnelScheme(enabled).Run(ctx =>
        {
            seen = ctx.Request.Scheme;
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext();
        context.Request.Scheme = "http";
        context.Request.Host = new HostString(host, 8080);
        await app.Build()(context);
        return seen;
    }

    [Theory]
    [Trait("Scenario", "OPS-T01")]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData("127.0.0.1")]
    public async Task EnabledTreatsLocalhostAsHttps(string host) => Assert.Equal("https", await SchemeAfterAsync(true, host));

    [Theory]
    [Trait("Scenario", "OPS-T02")]
    [InlineData("sdm.example.com")]
    [InlineData("localhost.evil.example")]
    [InlineData("31.70.201.179")]
    public async Task OtherHostsStayPlainHttp(string host) => Assert.Equal("http", await SchemeAfterAsync(true, host));

    [Fact]
    [Trait("Scenario", "OPS-T03")]
    public async Task DisabledChangesNothing() => Assert.Equal("http", await SchemeAfterAsync(false, "localhost"));
}
