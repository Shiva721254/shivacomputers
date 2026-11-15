using System.Reflection;
using ShivaRescue.Cli;
using ShivaRescue.Core;
using ShivaRescue.Domain;
using ShivaRescue.Linux;

var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
var options = CliOptions.Parse(args);

if (options.Error is not null)
{
    Console.Error.WriteLine("Error: " + options.Error);
    Console.Error.WriteLine("Run 'shiva-rescue help' for usage.");
    return ExitCodes.Usage;
}

var console = new ConsoleView(Console.Out, useColor: options.Color && !Console.IsOutputRedirected);

switch (options.Command)
{
    case "version":
        Console.WriteLine($"shiva-rescue {version}");
        return ExitCodes.Ok;

    case "help":
        console.Help(version);
        return ExitCodes.Ok;

    case "devices":
    {
        var runner = new ProcessCommandRunner();
        var disks = await new BlockDeviceReader(runner).ReadDisksAsync(CancellationToken.None);
        console.Devices(disks);
        return ExitCodes.Ok;
    }

    case "scan":
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };

        var system = new SystemRoot(options.Root);
        var runner = new ProcessCommandRunner();
        var hasher = RescueChecks.CreateHasher();
        var orchestrator = new DiagnosticOrchestrator(RescueChecks.Standard(system, runner, hasher));

        console.Header(version, options.Job, Environment.IsPrivilegedProcess, RescueChecks.UsesDevelopmentKey());
        var started = DateTimeOffset.Now;

        IReadOnlyList<Finding> findings;
        try
        {
            findings = await orchestrator.RunAsync(new Progress<CheckProgress>(console.Progress), cancel.Token);
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Scan cancelled.");
            return ExitCodes.Cancelled;
        }

        var report = new ScanReport(options.Job, $"linux-rescue/{version}", started, DateTimeOffset.Now, findings, RecommendationEngine.From(findings));
        console.Report(report);

        if (options.OutputFile is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(options.OutputFile));
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
            }

            await using var file = File.Create(options.OutputFile);
            ScanJsonWriter.Write(report, file);
            console.Saved(options.OutputFile);
        }

        return report.WorstStatus == FindingStatus.Critical ? ExitCodes.CriticalFindings : ExitCodes.Ok;
    }

    default:
        Console.Error.WriteLine($"Unknown command '{options.Command}'. Run 'shiva-rescue help'.");
        return ExitCodes.Usage;
}
