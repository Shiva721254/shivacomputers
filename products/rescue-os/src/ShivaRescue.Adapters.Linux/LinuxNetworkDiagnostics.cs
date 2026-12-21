using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using ShivaRescue.Application.Abstractions;

namespace ShivaRescue.Adapters.Linux;

/// <summary>The outbound part of the network check, kept behind an interface so tests never touch the network.</summary>
public interface IConnectivityTester
{
    Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken);

    Task<bool> ConnectAsync(IReadOnlyList<IPAddress> addresses, int port, CancellationToken cancellationToken);
}

/// <summary>DNS lookup and a plain TCP connect (no data is sent; the connection closes at once).</summary>
public sealed class SocketConnectivityTester : IConnectivityTester
{
    public async Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        try
        {
            return await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, cancellationToken);
        }
        catch (SocketException)
        {
            return [];
        }
    }

    public async Task<bool> ConnectAsync(IReadOnlyList<IPAddress> addresses, int port, CancellationToken cancellationToken)
    {
        using var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            await client.ConnectAsync([.. addresses], port, cancellationToken);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}

/// <summary>IPv4 addresses of an interface, from the .NET network stack (which reads netlink on Linux).</summary>
public static class ManagedAddressSource
{
    public static IReadOnlyList<string> Lookup(string interfaceName) =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.Name == interfaceName)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address.ToString())];
}

/// <summary>
/// Network check for the rescue system (FR-09): physical adapters from sysfs (wired or wireless, driver, link),
/// their IPv4 addresses, the default route and DNS servers. Only when an adapter has a real address does it send
/// anything: one DNS lookup of <see cref="DefaultProbeHost"/> and one TCP connect to port 443, each with a short
/// time limit, so an offline scan never waits long. Nothing on the customer's disks is touched.
/// </summary>
public sealed class LinuxNetworkDiagnostics(SystemRoot system, IConnectivityTester tester, Func<string, IReadOnlyList<string>> addresses, string probeHost = LinuxNetworkDiagnostics.DefaultProbeHost) : INetworkDiagnostics
{
    /// <summary>Shiva Computers' own site: the test reveals nothing to a third party.</summary>
    public const string DefaultProbeHost = "shivacomputers.nl";
    public const int ProbePort = 443;
    private const string NetClass = "/sys/class/net/";
    private const string LinkLocalPrefix = "169.254.";
    private static readonly TimeSpan ProbeTimeLimit = TimeSpan.FromSeconds(4);

    public async Task<CapabilityResult<NetworkReport>> GetNetworkAsync(CancellationToken cancellationToken)
    {
        if (!system.Exists(NetClass))
        {
            return Capability.Unavailable<NetworkReport>("/sys/class/net is not available.");
        }

        var adapters = ReadAdapters();
        var probe = adapters.Any(HasUsableAddress)
            ? await ProbeAsync(cancellationToken)
            : new ConnectivityProbe(false, probeHost, false, false, "No adapter has a network address, so nothing was sent.");
        return Capability.Ok(new NetworkReport(adapters, ReadDnsServers(), probe));
    }

    public static bool HasUsableAddress(NetworkAdapterInfo adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        return adapter.IPv4Addresses.Any(ip => !ip.StartsWith(LinkLocalPrefix, StringComparison.Ordinal));
    }

    private List<NetworkAdapterInfo> ReadAdapters()
    {
        var gateways = DefaultRouteInterfaces();
        return [.. system.ListDirectories(NetClass)
            .Where(name => name != "lo" && system.Exists(NetClass + name + "/device"))
            .Select(name => ReadAdapter(name, gateways.Contains(name)))];
    }

    private NetworkAdapterInfo ReadAdapter(string name, bool hasGateway)
    {
        var path = NetClass + name;
        var kind = system.Exists(path + "/wireless") || system.Exists(path + "/phy80211") ? NetworkKind.Wireless : NetworkKind.Wired;
        return new NetworkAdapterInfo(name, kind, DriverName(path), IsLinkUp(path), addresses(name), hasGateway);
    }

    /// <summary>"up", or "unknown" with carrier (some drivers never report "up" although the link works).</summary>
    private bool IsLinkUp(string interfacePath) => system.ReadText(interfacePath + "/operstate") switch
    {
        "up" => true,
        "unknown" => system.ReadText(interfacePath + "/carrier") == "1",
        _ => false,
    };

    /// <summary>The driver is the name of the <c>device/driver</c> symlink target.</summary>
    private string? DriverName(string interfacePath)
    {
        try
        {
            var target = new DirectoryInfo(system.Resolve(interfacePath + "/device/driver")).LinkTarget;
            return target is null ? null : Path.GetFileName(target.TrimEnd('/'));
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Interfaces with a default route, from <c>/proc/net/route</c> (destination 00000000).</summary>
    private HashSet<string> DefaultRouteInterfaces()
    {
        var lines = (system.ReadText("/proc/net/route") ?? string.Empty).Split('\n').Skip(1);
        return [.. lines
            .Select(line => line.Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries))
            .Where(columns => columns.Length > 2 && columns[1] == "00000000")
            .Select(columns => columns[0])];
    }

    private List<string> ReadDnsServers() =>
        [.. (system.ReadText("/etc/resolv.conf") ?? string.Empty).Split('\n')
            .Select(line => line.Split(' ', '\t').Where(part => part.Length > 0).ToArray())
            .Where(parts => parts.Length >= 2 && parts[0] == "nameserver")
            .Select(parts => parts[1])];

    private async Task<ConnectivityProbe> ProbeAsync(CancellationToken cancellationToken)
    {
        var resolved = await WithinLimit(token => tester.ResolveAsync(probeHost, token), [], cancellationToken);
        if (resolved.Count == 0)
        {
            return new ConnectivityProbe(true, probeHost, false, false, $"Name lookup (DNS) for {probeHost} failed or did not answer.");
        }

        var reachable = await WithinLimit(token => tester.ConnectAsync(resolved, ProbePort, token), false, cancellationToken);
        var detail = reachable ? null : $"No connection to {probeHost} on port {ProbePort.ToString(CultureInfo.InvariantCulture)} within the time limit.";
        return new ConnectivityProbe(true, probeHost, true, reachable, detail);
    }

    /// <summary>Runs one probe step with its own time limit; a step that times out gives <paramref name="fallback"/>.</summary>
    private static async Task<T> WithinLimit<T>(Func<CancellationToken, Task<T>> step, T fallback, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ProbeTimeLimit);
        try
        {
            return await step(limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return fallback;
        }
    }
}
