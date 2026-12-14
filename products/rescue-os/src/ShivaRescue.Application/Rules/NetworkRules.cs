using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Rules;

/// <summary>
/// Judges network data once for every platform (FR-09). The adapters and links are about the customer's device;
/// the address, DNS and internet results also depend on the shop's network, so they are written for the technician.
/// Not being connected is information, not a fault: the rescue system cannot join a Wi-Fi network by itself.
/// </summary>
public static class NetworkRules
{
    public const string Adapters = "network.adapters";
    public const string Link = "network.link";
    public const string Address = "network.address";
    public const string Dns = "network.dns";
    public const string Internet = "network.internet";
    private const string LinkLocalPrefix = "169.254.";

    public static IReadOnlyList<Finding> Assess(NetworkReport report, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(report);
        var findings = new List<Finding> { AssessAdapters(report.Adapters, now) };
        foreach (var adapter in report.Adapters)
        {
            findings.Add(AssessLink(adapter, now));
            if (adapter.LinkUp)
            {
                findings.Add(AssessAddress(adapter, now));
            }
        }

        findings.AddRange(AssessProbe(report, now));
        return findings;
    }

    public static Finding AssessAdapters(IReadOnlyList<NetworkAdapterInfo> adapters, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        if (adapters.Count == 0)
        {
            return new Finding(Adapters, FindingStatus.Info, "No network adapter found (none fitted, or its driver is missing)") { CollectedAt = now };
        }

        var wired = adapters.Count(a => a.Kind == NetworkKind.Wired);
        var wireless = adapters.Count - wired;
        return new Finding(Adapters, FindingStatus.Detected, $"{wired} wired and {wireless} wireless network adapter(s)")
        {
            Evidence = new Dictionary<string, string> { ["adapters"] = string.Join(", ", adapters.Select(a => $"{a.Name} ({a.Driver ?? "unknown driver"})")) },
            CollectedAt = now,
        };
    }

    public static Finding AssessLink(NetworkAdapterInfo adapter, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        var kind = adapter.Kind == NetworkKind.Wireless ? "wireless" : "wired";
        var (status, summary) = (adapter.LinkUp, adapter.Kind) switch
        {
            (true, _) => (FindingStatus.Pass, $"Connected ({kind})"),
            (false, NetworkKind.Wireless) => (FindingStatus.Info, "Wireless adapter found; not connected to a network"),
            _ => (FindingStatus.Info, "No link: no cable connected, or the other end is off"),
        };
        return new Finding(Link, status, summary, adapter.Name)
        {
            Evidence = new Dictionary<string, string> { ["kind"] = kind, ["driver"] = adapter.Driver ?? "unknown" },
            CollectedAt = now,
        };
    }

    public static Finding AssessAddress(NetworkAdapterInfo adapter, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        var routable = adapter.IPv4Addresses.Where(ip => !ip.StartsWith(LinkLocalPrefix, StringComparison.Ordinal)).ToList();
        var (status, summary) = routable.Count > 0
            ? (FindingStatus.Pass, adapter.HasDefaultGateway ? "Received a network address and a gateway (DHCP works)" : "Has a network address, but no gateway")
            : (FindingStatus.Degraded, adapter.IPv4Addresses.Count > 0
                ? "Only a self-assigned address (169.254.x.x): no answer from the network's DHCP server"
                : "Link is up but no network address was received (DHCP)");
        return new Finding(Address, status, summary, adapter.Name)
        {
            Evidence = new Dictionary<string, string> { ["ipv4"] = string.Join(", ", adapter.IPv4Addresses), ["defaultGateway"] = adapter.HasDefaultGateway ? "yes" : "no" },
            CollectedAt = now,
        };
    }

    public static IReadOnlyList<Finding> AssessProbe(NetworkReport report, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(report);
        var probe = report.Probe;
        var evidence = new Dictionary<string, string> { ["target"] = probe.Target, ["dnsServers"] = string.Join(", ", report.DnsServers) };
        if (!probe.Attempted)
        {
            return [new Finding(Internet, FindingStatus.Info, "Not tested: no adapter has a network address") { Evidence = evidence, CollectedAt = now }];
        }

        var dns = probe.DnsResolved
            ? new Finding(Dns, FindingStatus.Pass, "Name lookup (DNS) works") { Evidence = evidence, CollectedAt = now }
            : new Finding(Dns, FindingStatus.Degraded, "Name lookup (DNS) failed") { Evidence = evidence, CollectedAt = now };
        var (status, summary) = (probe.InternetReachable, probe.DnsResolved) switch
        {
            (true, _) => (FindingStatus.Pass, "Internet reachable"),
            (false, false) => (FindingStatus.Degraded, "Internet not reachable: name lookup (DNS) failed first"),
            _ => (FindingStatus.Degraded, probe.Detail ?? "Internet not reachable"),
        };
        var internet = new Finding(Internet, status, summary) { Evidence = evidence, CollectedAt = now };
        return [dns, internet];
    }
}
