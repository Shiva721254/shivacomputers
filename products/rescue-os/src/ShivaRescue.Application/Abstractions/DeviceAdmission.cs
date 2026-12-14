namespace ShivaRescue.Application.Abstractions;

/// <summary>
/// What identifies a block device for the length of one run: kernel name, major:minor number, size and the
/// device's own serial (or WWID). Kept in memory only; it is never logged or exported.
/// </summary>
public sealed record DeviceIdentity(string Name, string MajorMinor, long SizeSectors, string? Serial);

/// <summary>The answer of an <see cref="IDeviceAdmission"/> check for one device.</summary>
public sealed record DeviceAdmissionResult(bool Admitted, string Reason, DeviceIdentity? Identity)
{
    public static DeviceAdmissionResult Admit(string reason, DeviceIdentity identity) => new(true, reason, identity);

    public static DeviceAdmissionResult Refuse(string reason) => new(false, reason, null);
}

/// <summary>
/// Decides whether a command may touch a device at all, independent of consent and approvals.
/// In the rescue live system this is where the read-only guard is verified: a customer disk that is not
/// read-only (because the guard failed or never ran) is refused, so diagnostics cannot proceed on it.
/// Every host gets an explicit implementation; there is no permissive default.
/// </summary>
public interface IDeviceAdmission
{
    DeviceAdmissionResult Check(string devicePath);
}
