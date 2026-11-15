using ShivaRescue.Domain;

namespace ShivaRescue.Cli;

internal static class ExitCodes
{
    public const int Ok = 0;
    public const int Usage = 1;
    public const int CriticalFindings = 2;
    public const int Cancelled = 130;
}

/// <summary>Minimal argument parser; the CLI has few options and no third-party dependencies.</summary>
internal sealed record CliOptions
{
    public string Command { get; init; } = "help";

    public JobNumber? Job { get; init; }

    public string? OutputFile { get; init; }

    /// <summary>System root for sysfs/procfs reads. Only changed for testing against recorded data.</summary>
    public string Root { get; init; } = "/";

    public bool Color { get; init; } = true;

    public string? Error { get; init; }

    public static CliOptions Parse(IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            return new CliOptions();
        }

        var options = new CliOptions { Command = args[0] is "-h" or "--help" ? "help" : args[0] };

        for (var i = 1; i < args.Count; i++)
        {
            string? Next() => i + 1 < args.Count ? args[++i] : null;

            switch (args[i])
            {
                case "--job":
                    var value = Next();
                    if (!JobNumber.TryParse(value, out var job))
                    {
                        return options with { Error = $"--job needs a job number like SC-2026-0142, got '{value}'." };
                    }

                    options = options with { Job = job };
                    break;
                case "--out":
                    options = Next() is { } file ? options with { OutputFile = file } : options with { Error = "--out needs a file name." };
                    break;
                case "--root":
                    options = Next() is { } root ? options with { Root = root } : options with { Error = "--root needs a directory." };
                    break;
                case "--no-color":
                    options = options with { Color = false };
                    break;
                default:
                    return options with { Error = $"Unknown option '{args[i]}'." };
            }

            if (options.Error is not null)
            {
                return options;
            }
        }

        return options;
    }
}
