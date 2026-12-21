using System.Net;
using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Application.Rules;
using ShivaRescue.Domain;

namespace ShivaRescue.UnitTests;

/// <summary>Answers DNS and TCP from a script and records what would have been sent.</summary>
internal sealed class FakeConnectivityTester(bool resolves = true, bool connects = true) : IConnectivityTester
{
    public List<string> Calls { get; } = [];

    public Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        Calls.Add("dns " + host);
        return Task.FromResult<IReadOnlyList<IPAddress>>(resolves ? [IPAddress.Parse("192.0.2.10")] : []);
    }

    public Task<bool> ConnectAsync(IReadOnlyList<IPAddress> addresses, int port, CancellationToken cancellationToken)
    {
        Calls.Add($"tcp {addresses[0]}:{port}");
        return Task.FromResult(connects);
    }
}

public sealed class LinuxNetworkDiagnosticsTests : IDisposable
{
    private readonly FakeSystem _sys = new();

    public void Dispose() => _sys.Dispose();

    [Fact]
    public async Task Physical_wired_and_wireless_adapters_are_found_and_virtual_ones_ignored()
    {
        Laptop();
        var report = await Diagnose(new FakeConnectivityTester(), Addresses(("enp0s31f6", "192.168.1.23")));

        Assert.Equal(["enp0s31f6", "wlp2s0"], report.Adapters.Select(a => a.Name));
        var wired = report.Adapters[0];
        Assert.Equal((NetworkKind.Wired, true, true, "e1000e"), (wired.Kind, wired.LinkUp, wired.HasDefaultGateway, wired.Driver));
        Assert.Equal((NetworkKind.Wireless, false), (report.Adapters[1].Kind, report.Adapters[1].LinkUp));
        Assert.Equal(["192.168.1.1", "1.1.1.1"], report.DnsServers);
    }

    [Fact]
    public async Task With_an_address_it_tests_dns_and_one_tcp_connection_to_shiva_computers()
    {
        Laptop();
        var tester = new FakeConnectivityTester();

        var report = await Diagnose(tester, Addresses(("enp0s31f6", "192.168.1.23")));

        Assert.Equal(["dns shivacomputers.nl", "tcp 192.0.2.10:443"], tester.Calls);
        Assert.Equal((true, true, true), (report.Probe.Attempted, report.Probe.DnsResolved, report.Probe.InternetReachable));
    }

    [Fact]
    public async Task Without_a_real_address_nothing_is_sent()
    {
        Laptop();
        var tester = new FakeConnectivityTester();

        var report = await Diagnose(tester, Addresses(("enp0s31f6", "169.254.7.1")));

        Assert.Empty(tester.Calls);
        Assert.False(report.Probe.Attempted);
    }

    [Fact]
    public async Task A_failed_name_lookup_skips_the_connection()
    {
        Laptop();
        var tester = new FakeConnectivityTester(resolves: false);

        var report = await Diagnose(tester, Addresses(("enp0s31f6", "192.168.1.23")));

        Assert.Equal(["dns shivacomputers.nl"], tester.Calls);
        Assert.Equal((true, false, false), (report.Probe.Attempted, report.Probe.DnsResolved, report.Probe.InternetReachable));
    }

    [Theory]
    [InlineData("up", "0", true)]
    [InlineData("unknown", "1", true)]
    [InlineData("unknown", "0", false)]
    [InlineData("down", "1", false)]
    public async Task Link_is_up_when_the_kernel_says_up_or_unknown_with_carrier(string operstate, string carrier, bool expected)
    {
        _sys.File("/sys/class/net/eth0/operstate", operstate).File("/sys/class/net/eth0/carrier", carrier).Dir("/sys/class/net/eth0/device");

        var report = await Diagnose(new FakeConnectivityTester(), _ => []);

        Assert.Equal(expected, Assert.Single(report.Adapters).LinkUp);
    }

    [Fact]
    public async Task Without_sysfs_networking_the_check_is_unavailable()
    {
        var result = await new LinuxNetworkDiagnostics(_sys.SysRoot, new FakeConnectivityTester(), _ => []).GetNetworkAsync(CancellationToken.None);

        Assert.Equal(CapabilityStatus.Unavailable, result.Status);
    }

    private void Laptop()
    {
        _sys.File("/sys/class/net/lo/operstate", "unknown")
            .File("/sys/class/net/docker0/operstate", "up")
            .File("/sys/class/net/enp0s31f6/operstate", "up")
            .Dir("/sys/class/net/enp0s31f6/device")
            .Dir("/sys/bus/pci/drivers/e1000e")
            .File("/sys/class/net/wlp2s0/operstate", "down")
            .Dir("/sys/class/net/wlp2s0/device")
            .Dir("/sys/class/net/wlp2s0/wireless")
            .File("/proc/net/route", "Iface\tDestination\tGateway\tFlags\nenp0s31f6\t00000000\t0101A8C0\t0003\nenp0s31f6\t0001A8C0\t00000000\t0001")
            .File("/etc/resolv.conf", "# generated\nnameserver 192.168.1.1\nnameserver 1.1.1.1\nsearch lan");
        Directory.CreateSymbolicLink(Path.Combine(_sys.Root, "sys/class/net/enp0s31f6/device/driver"), "../../../../bus/pci/drivers/e1000e");
    }

    private async Task<NetworkReport> Diagnose(IConnectivityTester tester, Func<string, IReadOnlyList<string>> addresses)
    {
        var result = await new LinuxNetworkDiagnostics(_sys.SysRoot, tester, addresses).GetNetworkAsync(CancellationToken.None);
        Assert.True(result.IsSupported, result.Reason);
        return result.Value!;
    }

    private static Func<string, IReadOnlyList<string>> Addresses(params (string Name, string Address)[] assigned) =>
        name => [.. assigned.Where(a => a.Name == name).Select(a => a.Address)];
}

public class NetworkRulesTests
{
    private static readonly DateTimeOffset Now = Fixtures.Now;
    private static readonly ConnectivityProbe NotTried = new(false, "shivacomputers.nl", false, false, null);

    private static NetworkAdapterInfo Adapter(bool up, params string[] ips) => new("enp0s31f6", NetworkKind.Wired, "e1000e", up, ips, HasDefaultGateway: ips.Length > 0);

    [Fact]
    public void No_adapter_is_information_with_a_driver_hint()
    {
        var finding = NetworkRules.AssessAdapters([], Now);
        Assert.Equal(FindingStatus.Info, finding.Status);
        Assert.Contains("driver", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Not_being_connected_is_not_a_fault()
    {
        var findings = NetworkRules.Assess(new NetworkReport([Adapter(false), Adapter(false) with { Name = "wlp2s0", Kind = NetworkKind.Wireless }], [], NotTried), Now);

        Assert.DoesNotContain(findings, f => f.Status is FindingStatus.Degraded or FindingStatus.Repair or FindingStatus.Critical);
        Assert.Contains(findings, f => f.Check == NetworkRules.Internet && f.Summary.StartsWith("Not tested", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("192.168.1.23", FindingStatus.Pass)]
    [InlineData("169.254.7.1", FindingStatus.Degraded)]
    public void A_self_assigned_address_means_dhcp_did_not_answer(string ip, FindingStatus expected) =>
        Assert.Equal(expected, NetworkRules.AssessAddress(Adapter(true, ip), Now).Status);

    [Fact]
    public void A_connected_adapter_without_any_address_is_degraded() =>
        Assert.Equal(FindingStatus.Degraded, NetworkRules.AssessAddress(Adapter(true), Now).Status);

    [Theory]
    [InlineData(true, true, FindingStatus.Pass, FindingStatus.Pass)]
    [InlineData(false, false, FindingStatus.Degraded, FindingStatus.Degraded)]
    [InlineData(true, false, FindingStatus.Pass, FindingStatus.Degraded)]
    public void Dns_and_internet_results_follow_the_probe(bool dns, bool internet, FindingStatus dnsStatus, FindingStatus internetStatus)
    {
        var probe = new ConnectivityProbe(true, "shivacomputers.nl", dns, internet, null);
        var findings = NetworkRules.AssessProbe(new NetworkReport([Adapter(true, "192.168.1.23")], ["192.168.1.1"], probe), Now);

        Assert.Equal(dnsStatus, findings.Single(f => f.Check == NetworkRules.Dns).Status);
        Assert.Equal(internetStatus, findings.Single(f => f.Check == NetworkRules.Internet).Status);
        Assert.Equal("192.168.1.1", findings[0].Evidence["dnsServers"]);
    }

    [Fact]
    public void The_shop_network_results_stay_out_of_the_customer_report()
    {
        var probe = new ConnectivityProbe(true, "shivacomputers.nl", false, false, null);
        var findings = NetworkRules.Assess(new NetworkReport([Adapter(true, "169.254.7.1")], [], probe), Now);
        var report = SampleReports.Create(findings);

        var customer = CustomerReportPdf.CustomerFindings(report).Select(f => f.Check).ToList();

        Assert.Equal([NetworkRules.Adapters, NetworkRules.Link], customer);
        Assert.Equal(FindingStatus.Detected, CustomerReportPdf.HeadlineStatus(report));
    }
}
