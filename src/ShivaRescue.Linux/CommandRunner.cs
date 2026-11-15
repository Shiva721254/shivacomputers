using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace ShivaRescue.Linux;

public sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError, TimeSpan Duration)
{
    public static CommandResult NotFound(string tool) => new(127, string.Empty, $"{tool} is not installed.", TimeSpan.Zero);
}

/// <summary>Runs an allow-listed system tool. Arguments are always a list; nothing passes through a shell.</summary>
public interface ICommandRunner
{
    Task<CommandResult> RunAsync(string tool, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>
/// Production runner (development plan, section 7: execution controls):
/// allow-listed tools only, fixed argument arrays, a timeout, process-tree kill, C locale for stable parsing.
/// </summary>
public sealed class ProcessCommandRunner : ICommandRunner
{
    private static readonly string[] SearchPath = ["/usr/sbin", "/usr/bin", "/sbin", "/bin"];

    private static readonly HashSet<string> AllowedTools = new(StringComparer.Ordinal)
    {
        "lsblk",
        "smartctl",
    };

    public async Task<CommandResult> RunAsync(string tool, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (!AllowedTools.Contains(tool))
        {
            throw new InvalidOperationException($"Tool '{tool}' is not on the allow-list.");
        }

        var executable = Array.Find(SearchPath, dir => File.Exists(Path.Combine(dir, tool)));
        if (executable is null)
        {
            return CommandResult.NotFound(tool);
        }

        var start = new ProcessStartInfo(Path.Combine(executable, tool))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["LC_ALL"] = "C";
        start.Environment["LANG"] = "C";

        var clock = Stopwatch.StartNew();
        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            return new CommandResult(126, string.Empty, ex.Message, clock.Elapsed);
        }

        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{tool} did not finish within {timeout.TotalSeconds:0} s and was stopped.");
        }

        return new CommandResult(process.ExitCode, await stdout, await stderr, clock.Elapsed);
    }
}
