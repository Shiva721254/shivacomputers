using System.Text.RegularExpressions;
using ShivaRescue.Application.Abstractions;

namespace ShivaRescue.Adapters.Linux;

/// <summary>
/// Linux device admission from sysfs. In <c>enforceReadOnly</c> mode (the rescue live system) a device is
/// admitted only when the device and every partition on it report <c>ro = 1</c> and nothing is stacked on top
/// of them (device-mapper, LVM, RAID), because the read-only guard does not cover stacked devices.
/// On a development host the same identity is read, but writable disks are admitted with a warning reason.
/// </summary>
public sealed partial class LinuxDeviceAdmission(SystemRoot system, bool enforceReadOnly) : IDeviceAdmission
{
    public DeviceAdmissionResult Check(string devicePath)
    {
        if (DeviceName().Match(devicePath ?? string.Empty) is not { Success: true } match)
        {
            return DeviceAdmissionResult.Refuse($"'{devicePath}' is not a plain /dev device path.");
        }

        var name = match.Groups[1].Value;
        return ReadIdentity(name) is { } identity
            ? Decide(name, identity)
            : DeviceAdmissionResult.Refuse($"{name} is not present in sysfs, or its identity cannot be read.");
    }

    private DeviceAdmissionResult Decide(string name, DeviceIdentity identity) => FindProtectionProblem(name) switch
    {
        null => DeviceAdmissionResult.Admit($"{name}: read-only protection verified.", identity),
        var problem when enforceReadOnly => DeviceAdmissionResult.Refuse(problem),
        var problem => DeviceAdmissionResult.Admit($"Development host, not enforced: {problem}", identity),
    };

    private DeviceIdentity? ReadIdentity(string name)
    {
        var dir = "/sys/class/block/" + name;
        var majorMinor = system.ReadText(dir + "/dev");
        var size = system.ReadLong(dir + "/size");
        if (majorMinor is null || size is null)
        {
            return null;
        }

        var serial = system.ReadText(dir + "/wwid") ?? system.ReadText(dir + "/device/wwid") ?? system.ReadText(dir + "/device/serial");
        return new DeviceIdentity(name, majorMinor, size.Value, serial);
    }

    private string? FindProtectionProblem(string name)
    {
        foreach (var node in NodesOf(name))
        {
            if ((ReadOnlyProblem(node) ?? HolderProblem(node)) is { } problem)
            {
                return problem;
            }
        }

        return null;
    }

    private IEnumerable<string> NodesOf(string name)
    {
        yield return name;
        foreach (var child in system.ListDirectories("/sys/class/block/" + name))
        {
            if (system.Exists($"/sys/class/block/{name}/{child}/partition"))
            {
                yield return name + "/" + child;
            }
        }
    }

    private string? ReadOnlyProblem(string node) => system.ReadText($"/sys/class/block/{node}/ro") switch
    {
        "1" => null,
        "0" => $"{Leaf(node)} is writable: the read-only guard failed or did not run.",
        _ => $"The read-only state of {Leaf(node)} cannot be read.",
    };

    private string? HolderProblem(string node)
    {
        var holders = system.ListDirectories($"/sys/class/block/{node}/holders");
        return holders.Count == 0
            ? null
            : $"{Leaf(node)} has a stacked device on top ({string.Join(", ", holders)}); the read-only guard does not cover it.";
    }

    private static string Leaf(string node) => node[(node.LastIndexOf('/') + 1)..];

    [GeneratedRegex("^/dev/([a-z][a-z0-9]{0,31})$", RegexOptions.CultureInvariant)]
    private static partial Regex DeviceName();
}
