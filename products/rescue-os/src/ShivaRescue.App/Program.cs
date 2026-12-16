using Avalonia;
using ShivaRescue.App;

/// <summary>
/// Entry point. On a desktop (development, or a live system with X11/Wayland) the app opens a window.
/// With <c>--drm</c> it draws full-screen straight to the graphics card, which is how the live USB runs it
/// without a desktop environment.
/// </summary>
internal static class Program
{
    private const string DrmSwitch = "--drm";

    [STAThread]
    public static int Main(string[] args)
    {
        var builder = BuildAvaloniaApp();
        return args.Contains(DrmSwitch, StringComparer.Ordinal)
            ? builder.StartLinuxDrm([.. args.Where(a => a != DrmSwitch)], card: null, scaling: 1.0)
            : builder.StartWithClassicDesktopLifetime(args);
    }

    /// <summary>Also used by the visual designer and the headless UI tests.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont();
}
