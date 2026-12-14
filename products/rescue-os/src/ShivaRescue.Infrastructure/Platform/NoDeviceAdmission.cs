using ShivaRescue.Application.Abstractions;

namespace ShivaRescue.Infrastructure.Platform;

/// <summary>Device admission for hosts without a device adapter: every device is refused, explicitly.</summary>
public sealed class NoDeviceAdmission(string hostDescription) : IDeviceAdmission
{
    public DeviceAdmissionResult Check(string devicePath) =>
        DeviceAdmissionResult.Refuse($"No device admission is available on {hostDescription}.");
}
