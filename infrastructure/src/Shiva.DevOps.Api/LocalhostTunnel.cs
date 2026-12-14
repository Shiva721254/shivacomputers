namespace Shiva.DevOps.Api;

/// <summary>
/// Access through an SSH tunnel (<c>ssh -L 8080:127.0.0.1:8080</c>) before a TLS reverse proxy exists. The API port is
/// published on the server's 127.0.0.1 only, and the tunnel encrypts the traffic. With <c>Http:LocalhostTunnel</c> on,
/// a request addressed to localhost is treated as HTTPS, so the Secure, SameSite=Strict cookies keep working: browsers
/// accept Secure cookies on http://localhost because they treat it as a secure context. Any other host name stays
/// plain HTTP and is refused by the Secure cookie policy as before. Switch it off once a TLS reverse proxy is in front.
/// </summary>
public static class LocalhostTunnel
{
    public const string SettingKey = "Http:LocalhostTunnel";

    public static IApplicationBuilder UseLocalhostTunnelScheme(this IApplicationBuilder app, bool enabled) =>
        !enabled ? app : app.Use((context, next) =>
        {
            if (IsLocalhost(context.Request.Host.Host))
            {
                context.Request.Scheme = Uri.UriSchemeHttps;
            }

            return next(context);
        });

    public static bool IsLocalhost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || host is "127.0.0.1" or "[::1]" or "::1";
}
