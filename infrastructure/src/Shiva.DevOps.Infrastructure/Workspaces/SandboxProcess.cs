using System.Diagnostics;
using System.Text;

namespace Shiva.DevOps.Infrastructure.Workspaces;

/// <summary>
/// Runs one process with a scrubbed environment (no inherited secrets), a hard timeout that kills the whole process
/// tree, below-normal priority and a capped output buffer.
/// </summary>
internal static class SandboxProcess
{
    internal sealed record Result(int ExitCode, bool TimedOut, string Output);

    public static async Task<Result> RunAsync(string[] command, string workDir, string home, TimeSpan timeout, int maxChars, CancellationToken ct,
        IReadOnlyDictionary<string, string>? extraEnvironment = null)
    {
        using var p = new Process { StartInfo = StartInfo(command, workDir, home, extraEnvironment) };
        var output = new StringBuilder();
        void Append(string? line)
        {
            lock (output)
            {
                if (line is not null && output.Length < maxChars)
                {
                    output.AppendLine(line.Length + output.Length > maxChars ? line[..(maxChars - output.Length)] : line);
                }
            }
        }

        p.OutputDataReceived += (_, e) => Append(e.Data);
        p.ErrorDataReceived += (_, e) => Append(e.Data);
        p.Start();
        TryLowerPriority(p);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        var timedOut = !await WaitAsync(p, timeout, ct);
        lock (output)
        {
            return new Result(timedOut ? -1 : p.ExitCode, timedOut, output.ToString());
        }
    }

    private static async Task<bool> WaitAsync(Process p, TimeSpan timeout, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            await p.WaitForExitAsync(limit.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            p.Kill(entireProcessTree: true);
            await p.WaitForExitAsync(CancellationToken.None);
            ct.ThrowIfCancellationRequested();   // stop/revocation: propagate; otherwise it was the timeout
            return false;
        }
    }

    private static ProcessStartInfo StartInfo(string[] command, string workDir, string home, IReadOnlyDictionary<string, string>? extra)
    {
        var si = new ProcessStartInfo(command[0]) { WorkingDirectory = workDir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in command.Skip(1))
        {
            si.ArgumentList.Add(a);
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        si.Environment.Clear();
        si.Environment["PATH"] = path;
        si.Environment["HOME"] = home;
        si.Environment["USERPROFILE"] = home;
        si.Environment["DOTNET_CLI_HOME"] = home;
        si.Environment["NUGET_PACKAGES"] = Path.Combine(home, ".nuget");
        si.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        si.Environment["DOTNET_NOLOGO"] = "1";
        si.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        si.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var (k, v) in extra ?? new Dictionary<string, string>())
        {
            si.Environment[k] = v;   // secrets go through the environment, never the argument list (visible to other users)
        }

        return si;
    }

    private static void TryLowerPriority(Process p)
    {
        try
        {
            p.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // already exited or not permitted: the timeout still bounds CPU time
        }
    }
}
