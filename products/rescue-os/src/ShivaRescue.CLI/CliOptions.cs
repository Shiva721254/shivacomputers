using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Domain;

namespace ShivaRescue.CLI;

internal static class ExitCodes
{
    public const int Ok = 0;
    public const int Usage = 1;

    /// <summary>A critical finding, or the workflow routed to a safe path.</summary>
    public const int Attention = 2;

    /// <summary>The workflow was invalid, blocked or stopped.</summary>
    public const int NotCompleted = 3;

    public const int Cancelled = 130;
}

/// <summary>Minimal argument parser; the CLI has few options and no third-party dependencies.</summary>
internal sealed record CliOptions
{
    public IReadOnlyList<string> Positional { get; init; } = [];

    public JobNumber? Job { get; init; }

    public string Customer { get; init; } = "walk-in";

    /// <summary>How the customer's consent was recorded (for example "signed-intake-form").</summary>
    public string? Consent { get; init; }

    public bool AllowCopy { get; init; }

    /// <summary>Also write the customer PDF report in this language (<c>--pdf en</c> or <c>--pdf nl</c>).</summary>
    public ReportLanguage? Pdf { get; init; }

    public string? ConfigDir { get; init; }

    public string? ReportsDir { get; init; }

    public int? OlderThanDays { get; init; }

    public bool DryRun { get; init; }

    /// <summary>System root for sysfs/procfs reads. Only changed for testing against recorded data.</summary>
    public string Root { get; init; } = "/";

    public bool Color { get; init; } = true;

    public string? Error { get; init; }

    public string Command => Positional.Count > 0 ? Positional[0] : "help";

    public static CliOptions Parse(IReadOnlyList<string> args)
    {
        var options = new CliOptions();
        var positional = new List<string>();

        for (var i = 0; i < args.Count; i++)
        {
            string? Next() => i + 1 < args.Count ? args[++i] : null;
            var arg = args[i];

            switch (arg)
            {
                case "-h" or "--help":
                    positional.Insert(0, "help");
                    break;
                case "--job":
                    var value = Next();
                    if (!JobNumber.TryParse(value, out var job))
                    {
                        return options with { Error = $"--job needs a job number like SC-2026-0142, got '{value}'." };
                    }

                    options = options with { Job = job };
                    break;
                case "--customer":
                    options = Next() is { Length: > 0 } c ? options with { Customer = c } : options with { Error = "--customer needs a reference." };
                    break;
                case "--consent":
                    options = Next() is { Length: > 0 } m ? options with { Consent = m } : options with { Error = "--consent needs how consent was given, e.g. signed-intake-form." };
                    break;
                case "--pdf":
                    options = ParsePdf(Next()) is { } language ? options with { Pdf = language } : options with { Error = "--pdf needs a language: en or nl." };
                    break;
                case "--allow-copy":
                    options = options with { AllowCopy = true };
                    break;
                case "--config":
                    options = Next() is { } cfg ? options with { ConfigDir = cfg } : options with { Error = "--config needs a directory." };
                    break;
                case "--reports":
                    options = Next() is { } r ? options with { ReportsDir = r } : options with { Error = "--reports needs a directory." };
                    break;
                case "--older-than":
                    options = ParsePositiveDays(Next()) is { } days ? options with { OlderThanDays = days } : options with { Error = "--older-than needs a whole number of days (>= 1)." };
                    break;
                case "--dry-run":
                    options = options with { DryRun = true };
                    break;
                case "--root":
                    options = Next() is { } root ? options with { Root = root } : options with { Error = "--root needs a directory." };
                    break;
                case "--no-color":
                    options = options with { Color = false };
                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        return options with { Error = $"Unknown option '{arg}'." };
                    }

                    positional.Add(arg);
                    break;
            }

            if (options.Error is not null)
            {
                return options;
            }
        }

        return options with { Positional = positional };
    }

    private static ReportLanguage? ParsePdf(string? value) => value?.ToLowerInvariant() switch
    {
        "en" => ReportLanguage.English,
        "nl" => ReportLanguage.Dutch,
        _ => null,
    };

    private static int? ParsePositiveDays(string? value) =>
        int.TryParse(value, out var days) && days >= 1 ? days : null;
}
