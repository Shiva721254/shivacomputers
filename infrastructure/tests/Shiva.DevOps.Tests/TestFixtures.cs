using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;
using Shiva.DevOps.Worker;

namespace Shiva.DevOps.Tests;

/// <summary>
/// Connection settings for the isolated test PostgreSQL server, taken from the environment only:
///   SDM_TEST_PG_HOST, SDM_TEST_PG_PORT, SDM_TEST_PG_SUPERUSER, SDM_TEST_PG_SUPERUSER_PASSWORD,
///   SDM_MIGRATOR_PASSWORD, SDM_APP_PASSWORD, SDM_BACKUP_PASSWORD.
/// The roles must exist (infrastructure/postgres/init-test.sql). No credentials are stored in source.
/// </summary>
public static class TestEnvironment
{
    public static string Host => Get("SDM_TEST_PG_HOST", "127.0.0.1");
    public static int Port => int.Parse(Get("SDM_TEST_PG_PORT", "55433"), System.Globalization.CultureInfo.InvariantCulture);
    public static string Superuser => Get("SDM_TEST_PG_SUPERUSER", "sdm_test_admin");
    public static string SuperuserPassword => Required("SDM_TEST_PG_SUPERUSER_PASSWORD");
    public static string MigratorPassword => Required("SDM_MIGRATOR_PASSWORD");
    public static string AppPassword => Required("SDM_APP_PASSWORD");
    public static string BackupPassword => Required("SDM_BACKUP_PASSWORD");

    public static string Connection(string database, string user, string password) =>
        new NpgsqlConnectionStringBuilder { Host = Host, Port = Port, Database = database, Username = user, Password = password, Pooling = true, MaxPoolSize = 20 }.ConnectionString;

    private static string Get(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v
        ? v
        : throw new InvalidOperationException($"{name} must be set for database tests (see infrastructure/postgres/init-test.sql).");
}

/// <summary>A uniquely named, owned database with the schema migrated by the migrator role. Dropped on dispose.</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private TestDatabase(string name) => Name = name;

    public string Name { get; }

    public string AppConnection => TestEnvironment.Connection(Name, "sdm_app", TestEnvironment.AppPassword);

    public string MigratorConnection => TestEnvironment.Connection(Name, "sdm_migrator", TestEnvironment.MigratorPassword);

    public string BackupConnection => TestEnvironment.Connection(Name, "sdm_backup", TestEnvironment.BackupPassword);

    public static async Task<TestDatabase> CreateAsync(bool migrate = true)
    {
        var db = new TestDatabase("sdm_t_" + Guid.NewGuid().ToString("N")[..20]);
        await db.PrepareAsync(migrate);
        return db;
    }

    /// <summary>Historical migration exact target (SDM-P02-R01-F01): the first, original migration only.</summary>
    public const string InitialMigration = "20261126094439_InitialFoundation";

    /// <summary>
    /// An isolated empty database migrated by the migrator role to exactly <paramref name="targetMigration"/> through EF's
    /// IMigrator (same history table and connection configuration as the production migrate command).
    /// </summary>
    public static async Task<TestDatabase> CreateAtMigrationAsync(string targetMigration)
    {
        var db = new TestDatabase("sdm_t_" + Guid.NewGuid().ToString("N")[..20]);
        await db.PrepareAsync(migrate: false);
        await db.MigrateToAsync(targetMigration);
        return db;
    }

    /// <summary>Applies migrations up to <paramref name="targetMigration"/> (null = latest) with the migrator role.</summary>
    public async Task MigrateToAsync(string? targetMigration)
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<SdmDbContext>()
            .UseNpgsql(MigratorConnection, n => n.MigrationsHistoryTable("__ef_migrations_history", SdmDbContext.Schema)).Options;
        await using var context = new SdmDbContext(options);
        await Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>(context).MigrateAsync(targetMigration);
    }

    public static async Task<TestDatabase> CreateEmptyForRestoreAsync()
    {
        var db = new TestDatabase("sdm_r_" + Guid.NewGuid().ToString("N")[..20]);
        await db.PrepareAsync(migrate: false);
        return db;
    }

    private async Task PrepareAsync(bool migrate)
    {
        await using (var admin = new NpgsqlConnection(TestEnvironment.Connection("postgres", TestEnvironment.Superuser, TestEnvironment.SuperuserPassword)))
        {
            await admin.OpenAsync();
            await Exec(admin, $"CREATE DATABASE \"{Name}\" OWNER sdm_migrator");
        }

        await using (var admin = new NpgsqlConnection(TestEnvironment.Connection(Name, TestEnvironment.Superuser, TestEnvironment.SuperuserPassword)))
        {
            await admin.OpenAsync();
            await Exec(admin, $"""
                REVOKE ALL ON DATABASE "{Name}" FROM PUBLIC;
                GRANT CONNECT ON DATABASE "{Name}" TO sdm_migrator, sdm_app, sdm_backup;
                REVOKE CREATE ON SCHEMA public FROM PUBLIC;
                CREATE SCHEMA sdm AUTHORIZATION sdm_migrator;
                GRANT USAGE ON SCHEMA sdm TO sdm_app, sdm_backup;
                ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO sdm_app;
                ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT USAGE, SELECT ON SEQUENCES TO sdm_app;
                ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT SELECT ON TABLES TO sdm_backup;
                ALTER DEFAULT PRIVILEGES FOR ROLE sdm_migrator IN SCHEMA sdm GRANT SELECT ON SEQUENCES TO sdm_backup;
                """);
        }

        if (migrate)
        {
            await DependencyInjection.MigrateAsync(MigratorConnection, CancellationToken.None);
        }
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(TestEnvironment.Connection("postgres", TestEnvironment.Superuser, TestEnvironment.SuperuserPassword));
        await admin.OpenAsync();
        await Exec(admin, $"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)");
    }

    public async Task<T> ScalarAsync<T>(string sql, string? connection = null)
    {
        await using var conn = new NpgsqlConnection(connection ?? AppConnection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        return (T)(await cmd.ExecuteScalarAsync())!;
    }

    public async Task ExecAsync(string sql, string? connection = null)
    {
        await using var conn = new NpgsqlConnection(connection ?? AppConnection);
        await conn.OpenAsync();
        await Exec(conn, sql);
    }

    private static async Task Exec(NpgsqlConnection conn, string sql)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}

/// <summary>Controllable clock shared by the API, cookies and stores in tests.</summary>
public sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = DateTimeOffset.UtcNow;

    public override DateTimeOffset GetUtcNow() => now;

    public void Advance(TimeSpan by) => now += by;
}

/// <summary>Builds the infrastructure + worker services (no web host) against a test database.</summary>
public sealed class ServiceHarness : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    public ServiceHarness(TestDatabase database, TestClock? clock = null, Action<IServiceCollection>? configure = null)
    {
        Clock = clock ?? new TestClock();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sdm"] = database.AppConnection,
            ["Observer:Mode"] = "Synthetic",
            ["Sync:LeaseSeconds"] = "60",
            ["Sync:HeartbeatSeconds"] = "15",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        Shiva.DevOps.Worker.Program.Configure(services, config);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddIdentityCore<AppUser>(DependencyInjection.ConfigureSdmIdentity).AddSdmIdentityStores();
        configure?.Invoke(services);
        provider = services.BuildServiceProvider();
    }

    public TestClock Clock { get; }

    public IServiceProvider Services => provider;

    public SyntheticProviderState Provider => provider.GetRequiredService<SyntheticProviderState>();

    public RepositorySyncWorker Worker => provider.GetRequiredService<RepositorySyncWorker>();

    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = provider.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public Task<GitHubInstallation> SeedInstallationAsync() =>
        WithScopeAsync(sp => sp.GetRequiredService<SdmSetup>().EnsureSyntheticInstallationAsync(CancellationToken.None));

    /// <summary>Creates a job directly (as an owner with MFA would) and returns it.</summary>
    public Task<Result<SyncAcceptedDto>> RequestSyncAsync(Guid installationId, string key) =>
        WithScopeAsync(sp => sp.GetRequiredService<RepositorySyncService>()
            .RequestAsync(new Actor(Guid.NewGuid(), IsOwner: true, MfaSatisfied: true, "test-correlation"), installationId, key, CancellationToken.None));

    public Task<SyncJob?> GetJobAsync(Guid id) => WithScopeAsync(sp => sp.GetRequiredService<ISyncJobStore>().GetAsync(id, CancellationToken.None));

    public Task<T> DbAsync<T>(Func<SdmDbContext, Task<T>> query) => WithScopeAsync(sp => query(sp.GetRequiredService<SdmDbContext>()));

    public ValueTask DisposeAsync() => provider.DisposeAsync();
}

/// <summary>
/// Test-only observer decorator around the synthetic provider: lets a test reshape individual results (partial pages,
/// 304 responses) or pause inside a provider call, without touching the product's synthetic fault model.
/// </summary>
public sealed class ScriptedObserver(IGitHubObserver inner) : IGitHubObserver
{
    public Func<ObserverResult<ObservedRef>, ObserverResult<ObservedRef>>? Refs { get; set; }
    public Func<ObserverResult<ObservedPullRequest>, ObserverResult<ObservedPullRequest>>? PullRequests { get; set; }
    public Func<ObserverResult<ObservedPipeline>, ObserverResult<ObservedPipeline>>? Pipelines { get; set; }
    public Func<CancellationToken, Task>? BeforeRefs { get; set; }
    public int ProviderCalls { get; private set; }

    public ProviderMode Mode => inner.Mode;

    public Task<ObserverResult<ObservedRepository>> GetRepositoriesAsync(InstallationReference installation, CancellationToken cancellationToken)
    {
        ProviderCalls++;
        return inner.GetRepositoriesAsync(installation, cancellationToken);
    }

    public Task<ObserverResult<ObservedRepository>> GetRepositoryAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        inner.GetRepositoryAsync(installation, repository, cancellationToken);

    public async Task<ObserverResult<ObservedRef>> GetRefsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken)
    {
        ProviderCalls++;
        if (BeforeRefs is { } hook)
        {
            await hook(cancellationToken);
        }

        var result = await inner.GetRefsAsync(installation, repository, cancellationToken);
        return Refs is null ? result : Refs(result);
    }

    public async Task<ObserverResult<ObservedPullRequest>> GetPullRequestsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken)
    {
        ProviderCalls++;
        var result = await inner.GetPullRequestsAsync(installation, repository, cancellationToken);
        return PullRequests is null ? result : PullRequests(result);
    }

    public async Task<ObserverResult<ObservedPipeline>> GetPipelinesAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken)
    {
        ProviderCalls++;
        var result = await inner.GetPipelinesAsync(installation, repository, cancellationToken);
        return Pipelines is null ? result : Pipelines(result);
    }

    /// <summary>Same items, first one only, reported as a partial page.</summary>
    public static ObserverResult<T> FirstOnlyPartial<T>(ObserverResult<T> r) =>
        r with { Status = ObservationStatus.Partial, Items = r.Items.Take(1).ToList() };
}

/// <summary>The real API in-process (TestServer) with a test database, a test clock and HTTPS cookies.</summary>
public sealed class ApiFactory(TestDatabase database, TestClock clock, IReadOnlyDictionary<string, string>? settings = null, Action<IServiceCollection>? services = null)
    : WebApplicationFactory<Shiva.DevOps.Api.Program>
{
    public TestClock Clock { get; } = clock;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Sdm", database.AppConnection);
        builder.UseSetting("Observer:Mode", "Synthetic");
        builder.UseSetting("Security:AuthAttemptsPerMinute", "1000");
        builder.UseSetting("Security:MfaAttemptsPerMinute", "1000");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<TimeProvider>(Clock);
            services?.Invoke(s);
        });
    }

    public async Task<TestUser> ProvisionAsync(string role, bool enrolMfa)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@example.test";
        var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)); // ephemeral, never persisted outside the test DB
        await using var scope = Services.CreateAsyncScope();
        var setup = scope.ServiceProvider.GetRequiredService<SdmSetup>();
        var user = await setup.ProvisionUserAsync(email, password, role, CancellationToken.None);
        var client = NewClient();
        var test = new TestUser(user.Id, email, password, client, this);
        if (enrolMfa)
        {
            await test.SignInAsync();
            await test.EnrolMfaAsync();
        }

        return test;
    }

    public SdmClient NewClient() => new(CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true, AllowAutoRedirect = false }));

    public Task<T> ScopeAsync<T>(Func<IServiceProvider, Task<T>> action) => Scoped(action);

    private async Task<T> Scoped<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }
}

public sealed class TestUser(Guid id, string email, string password, SdmClient client, ApiFactory factory)
{
    public Guid Id { get; } = id;
    public string Email { get; } = email;
    public string Password { get; } = password;
    public SdmClient Client { get; set; } = client;
    public string? AuthenticatorKey { get; private set; }
    public string? LastLoginStatus { get; private set; }
    public IReadOnlyList<string> RecoveryCodes { get; private set; } = [];

    public async Task<HttpResponseMessage> SignInAsync(SdmClient? via = null)
    {
        var c = via ?? Client;
        c.ResetCsrf();
        var response = await c.PostAsync("/api/v1/auth/login", new { email = Email, password = Password });
        await response.Content.LoadIntoBufferAsync();
        var status = response.IsSuccessStatusCode ? JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString() : null;
        LastLoginStatus = status;
        if (status == "mfa_required")
        {
            c.ResetCsrf();
            response = await c.PostAsync("/api/v1/auth/login/mfa", new { code = Totp.Code(AuthenticatorKey!, factory.Clock.GetUtcNow()) });
            await response.Content.LoadIntoBufferAsync();
        }

        c.ResetCsrf();
        return response;
    }

    /// <summary>
    /// Fresh sign-in after the test clock moved: the framework authenticator check uses wall-clock time, so the second
    /// factor is satisfied with one of this user's ephemeral recovery codes (each code is consumed once).
    /// </summary>
    public async Task<HttpResponseMessage> ReauthenticateAsync()
    {
        Client.ResetCsrf();
        var response = await Client.PostAsync("/api/v1/auth/login", new { email = Email, password = Password });
        await response.Content.LoadIntoBufferAsync();
        if (response.IsSuccessStatusCode && RecoveryCodes.Count > 0)
        {
            Client.ResetCsrf();
            var code = RecoveryCodes[0];
            RecoveryCodes = RecoveryCodes.Skip(1).ToList();
            response = await Client.PostAsync("/api/v1/auth/login/recovery", new { code });
            await response.Content.LoadIntoBufferAsync();
        }

        Client.ResetCsrf();
        return response;
    }

    public async Task EnrolMfaAsync()
    {
        var response = await Client.PostAsync("/api/v1/auth/mfa/setup");
        response.EnsureSuccessStatusCode();
        AuthenticatorKey = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString();
        var enable = await Client.PostAsync("/api/v1/auth/mfa/enable", new { code = Totp.Code(AuthenticatorKey!, factory.Clock.GetUtcNow()) });
        enable.EnsureSuccessStatusCode();
        RecoveryCodes = (await enable.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes").EnumerateArray().Select(e => e.GetString()!).ToList();
        Client.ResetCsrf();
    }
}

/// <summary>HTTP client that follows the SPA protocol: fetch an anti-forgery token, then send it on mutations.</summary>
public sealed class SdmClient(HttpClient http)
{
    private string? csrf;

    public HttpClient Http { get; } = http;

    public void ResetCsrf() => csrf = null;

    public async Task<string> CsrfAsync()
    {
        csrf ??= (await Http.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf")).GetProperty("token").GetString();
        return csrf!;
    }

    public Task<HttpResponseMessage> GetAsync(string path) => Http.GetAsync(path);

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null, IDictionary<string, string>? headers = null) => SendAsync(HttpMethod.Post, path, body, headers);

    public Task<HttpResponseMessage> PatchAsync(string path, object body, IDictionary<string, string>? headers = null) => SendAsync(HttpMethod.Patch, path, body, headers);

    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path, null, null);

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, IDictionary<string, string>? headers, bool includeCsrf = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (includeCsrf)
        {
            request.Headers.Add("X-XSRF-TOKEN", await CsrfAsync());
        }

        foreach (var (k, v) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.TryAddWithoutValidation(k, v);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await Http.SendAsync(request);
    }

    public async Task<JsonElement> JsonAsync(string path, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await Http.GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}

/// <summary>RFC 6238 TOTP (SHA-1, 30 s, 6 digits) for driving MFA in tests with ephemeral keys.</summary>
public static class Totp
{
    public static string Code(string base32Key, DateTimeOffset at)
    {
        var key = Base32(base32Key);
        var counter = at.ToUnixTimeSeconds() / 30;
        var bytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(bytes);
        }

#pragma warning disable CA5350 // TOTP is defined over HMAC-SHA1
        var hash = HMACSHA1.HashData(key, bytes);
#pragma warning restore CA5350
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] Base32(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var clean = input.TrimEnd('=').ToUpperInvariant().Replace(" ", string.Empty, StringComparison.Ordinal);
        var output = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)(buffer >> (bits - 8)));
                bits -= 8;
            }
        }

        return [.. output];
    }
}

/// <summary>Controlled HTTP fixture for the real GitHub adapter: records every request; never touches the network.</summary>
public sealed class FixtureHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler, IControlledHttpFixture
{
    public List<(HttpMethod Method, Uri Uri)> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add((request.Method, request.RequestUri!));
        return Task.FromResult(respond(request));
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK, string? link = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        if (link is not null)
        {
            response.Headers.TryAddWithoutValidation("Link", link);
        }

        return response;
    }
}

/// <summary>
/// Isolated loopback HTTPS server for transport verification. Every TLS connection is accepted on 127.0.0.1 whatever
/// host name the client asked for; requests are counted per SNI host so a test can prove that a destination was never
/// contacted. Uses an ephemeral self-signed certificate that only the test's client callback trusts. No external I/O.
/// </summary>
public sealed class LoopbackTlsServer : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Func<string, string, (int Status, IReadOnlyDictionary<string, string> Headers, byte[] Body, bool OmitContentLength)> respond;
    private readonly Task loop;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> connections = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Collections.Concurrent.ConcurrentQueue<(string Sni, string HostHeader, string Target)> requests = new();

    public LoopbackTlsServer(Func<string, string, (int Status, IReadOnlyDictionary<string, string> Headers, byte[] Body, bool OmitContentLength)> respond)
    {
        this.respond = respond;
        Certificate = CreateCertificate("api.github.com", "redirect-target.test");
        listener.Start();
        loop = Task.Run(AcceptLoopAsync);
    }

    public X509Certificate2 Certificate { get; }

    public System.Collections.Concurrent.ConcurrentQueue<string> Errors { get; } = new();

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>TCP connections the client opened, keyed by the host name it believed it was connecting to.</summary>
    public int ConnectionsTo(string host) => connections.TryGetValue(host, out var n) ? n : 0;

    public IReadOnlyList<(string Sni, string HostHeader, string Target)> Requests => requests.ToList();

    public int RequestsTo(string host) => requests.Count(r => string.Equals(r.Sni, host, StringComparison.OrdinalIgnoreCase) || r.HostHeader.StartsWith(host, StringComparison.OrdinalIgnoreCase));

    /// <summary>Points a client handler at this server for every host, counting connection attempts per host.</summary>
    public void Attach(SocketsHttpHandler handler)
    {
        handler.UseProxy = false;   // test-only: talk to the loopback server directly, never through an environment proxy
        handler.ConnectCallback = async (context, ct) =>
        {
            connections.AddOrUpdate(context.DnsEndPoint.Host, 1, (_, n) => n + 1);
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, Port), ct);
            return new NetworkStream(socket, ownsSocket: true);
        };
        var thumbprint = Certificate.Thumbprint;
        handler.SslOptions = new SslClientAuthenticationOptions
        {
            RemoteCertificateValidationCallback = (_, cert, _, _) => cert is not null && string.Equals(new X509Certificate2(cert).Thumbprint, thumbprint, StringComparison.Ordinal),
        };
    }

    private async Task AcceptLoopAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop.Token);
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                return;
            }

            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        await using (var tls = new SslStream(client.GetStream(), leaveInnerStreamOpen: false))
        {
            try
            {
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = Certificate }, stop.Token);
                var header = new StringBuilder();
                var buffer = new byte[1];
                while (!header.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && header.Length < 16_384
                       && await tls.ReadAsync(buffer, stop.Token) == 1)
                {
                    header.Append((char)buffer[0]);
                }

                var lines = header.ToString().Split("\r\n");
                var target = lines[0].Split(' ').ElementAtOrDefault(1) ?? string.Empty;
                var host = lines.FirstOrDefault(l => l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))?[5..].Trim() ?? string.Empty;
                var sni = tls.TargetHostName;
                requests.Enqueue((sni, host, target));
                var (status, headers, body, omitLength) = respond(sni, target);
                var response = new StringBuilder($"HTTP/1.1 {status} Fixture\r\nConnection: close\r\n");
                if (!omitLength)
                {
                    response.Append($"Content-Length: {body.Length}\r\n");
                }

                foreach (var (k, v) in headers)
                {
                    response.Append($"{k}: {v}\r\n");
                }

                response.Append("\r\n");
                await tls.WriteAsync(Encoding.ASCII.GetBytes(response.ToString()), stop.Token);
                await tls.WriteAsync(body, stop.Token);
                await tls.FlushAsync(stop.Token);
            }
            catch (Exception ex)
            {
                Errors.Enqueue(ex.GetType().Name + ": " + ex.Message);   // surfaced to tests; never contains secrets
            }
        }
    }

    private static X509Certificate2 CreateCertificate(params string[] hosts)
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new CertificateRequest("CN=sdm-loopback-fixture", key, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        foreach (var host in hosts)
        {
            san.AddDnsName(host);
        }

        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new System.Security.Cryptography.Oid("1.3.6.1.5.5.7.3.1")], false));
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
        return X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pkcs12), null);
    }

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();
        listener.Stop();
        try
        {
            await loop;
        }
        catch (OperationCanceledException)
        {
        }

        Certificate.Dispose();
        stop.Dispose();
    }
}

[CollectionDefinition("database", DisableParallelization = true)]
public sealed class DatabaseCollection;
