using System.Runtime.InteropServices;
using ShivaRescue.Application.Abstractions;

namespace ShivaRescue.Infrastructure.Hosting;

/// <summary>
/// Detects the host so the composition root can pick the right adapters.
/// Linux rescue: the live medium is mounted at <c>/run/live/medium</c>, or the image's build-info file exists.
/// WinPE: Windows with the <c>HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\WinPE</c> registry key.
/// </summary>
public sealed class EnvironmentService(
    string liveMediumPath = "/run/live/medium",
    string buildInfoPath = "/etc/shiva-rescue/build-info") : IEnvironmentService
{
    public const string ManifestPlatformLinux = "linux";
    public const string ManifestPlatformWindows = "windows";
    public const string ManifestPlatformWinPE = "winpe";

    public HostEnvironment Detect()
    {
        var privileged = Environment.IsPrivilegedProcess;

        if (OperatingSystem.IsLinux())
        {
            var os = RuntimeInformation.OSDescription;
            // Either sign means the rescue image: fail safe, so device admission enforces read-only disks.
            return Directory.Exists(liveMediumPath) || File.Exists(buildInfoPath)
                ? new HostEnvironment(HostPlatform.LinuxRescue, "Shiva Rescue OS live system (" + os + ")", privileged)
                : new HostEnvironment(HostPlatform.Linux, "Linux (" + os + ")", privileged);
        }

        if (OperatingSystem.IsWindows())
        {
            return IsWinPE()
                ? new HostEnvironment(HostPlatform.WinPE, "Windows PE", privileged)
                : new HostEnvironment(HostPlatform.Windows, RuntimeInformation.OSDescription, privileged);
        }

        return new HostEnvironment(HostPlatform.Unknown, RuntimeInformation.OSDescription, privileged);
    }

    /// <summary>The platform name used in the tool manifest for a host.</summary>
    public static string ManifestPlatform(HostPlatform platform) => platform switch
    {
        HostPlatform.LinuxRescue or HostPlatform.Linux => ManifestPlatformLinux,
        HostPlatform.WinPE => ManifestPlatformWinPE,
        HostPlatform.Windows => ManifestPlatformWindows,
        _ => "unknown",
    };

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool IsWinPE()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WinPE");
        return key is not null;
    }
}
