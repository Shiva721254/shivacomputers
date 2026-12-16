using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;
using ShivaRescue.Domain;

namespace ShivaRescue.Infrastructure.Commands;

/// <summary>
/// The shared command executor. In order: find the tool in the manifest, check the platform, validate the
/// typed arguments, authorize through the permission service, resolve and verify the executable, run it
/// without a shell under a time limit, and write one redacted audit record per request, including refusals.
/// A command scoped to a device also passes <see cref="IDeviceAdmission"/>: the device must be admitted (in the
/// rescue system: verified read-only) and keep the identity it had when first seen in this run, before and after
/// the command. A device that changes identity is refused, and a result from a device that changed is discarded.
/// </summary>
public sealed class ProcessCommandExecutor(
    ToolManifest manifest,
    PermissionService permissions,
    IAuditLog audit,
    IDeviceAdmission admission,
    string platform,
    string? toolsRoot = null,
    TimeProvider? time = null) : ICommandExecutor
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, DeviceIdentity> _pinned = new(StringComparer.Ordinal);

    public async Task<CommandResult> ExecuteAsync(CommandRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tool = manifest.Find(request.ToolId);

        if (tool is null)
        {
            return Refuse(request, null, CommandOutcome.Denied, $"Tool '{request.ToolId}' is not in the tool manifest.");
        }

        if (!tool.SupportsPlatform(platform))
        {
            return Refuse(request, tool, CommandOutcome.Unsupported, $"{tool.Id} is not defined for platform '{platform}'.");
        }

        var errors = CommandValidator.Validate(request, tool);
        if (errors.Count > 0)
        {
            return Refuse(request, tool, CommandOutcome.Denied, string.Join(" ", errors));
        }

        var decision = permissions.Authorize(new ToolPermissionProfile(tool.Id, tool.SafetyClass, tool.MetadataOnly), request.SafetyClass, request.Target, request.ActionId);
        if (!decision.Allowed)
        {
            return Refuse(request, tool, CommandOutcome.Denied, decision.Reason);
        }

        if (AdmitDevice(request.Target) is { } refusal)
        {
            return Refuse(request, tool, CommandOutcome.Denied, refusal);
        }

        var executable = Resolve(tool);
        if (executable is null)
        {
            return Refuse(request, tool, CommandOutcome.Unavailable, $"{tool.Executable} is not installed.");
        }

        if (tool.Sha256 is not null && !await HashMatchesAsync(executable, tool.Sha256, cancellationToken))
        {
            return Refuse(request, tool, CommandOutcome.Denied, $"{tool.Executable} failed its integrity check (SHA-256 mismatch).");
        }

        var timeout = request.Timeout is { } t && t < tool.MaxTimeout ? t : tool.MaxTimeout;
        var result = await RunAsync(request, executable, timeout, cancellationToken);
        if (AdmitDevice(request.Target) is { } changed)
        {
            return Refuse(request, tool, CommandOutcome.Denied, "Result discarded: " + changed);
        }

        Record(request, tool, decision.Reason, result);
        return result;
    }

    /// <summary>Returns null when the target may be used, otherwise the reason it may not.</summary>
    private string? AdmitDevice(string? target)
    {
        if (target is null)
        {
            return null;
        }

        var check = admission.Check(target);
        if (!check.Admitted || check.Identity is null)
        {
            return check.Reason;
        }

        var first = _pinned.GetOrAdd(target, check.Identity);
        return first == check.Identity ? null : $"{target} is no longer the device first seen in this run (identity changed).";
    }

    private static async Task<CommandResult> RunAsync(CommandRequest request, string executable, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        foreach (var argument in request.Arguments)
        {
            start.ArgumentList.Add(argument.Value);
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
            return CommandResult.NotRun(request.OperationId, CommandOutcome.Failed, ex.Message);
        }

        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            var outcome = cancellationToken.IsCancellationRequested ? CommandOutcome.Cancelled : CommandOutcome.TimedOut;
            return new CommandResult(request.OperationId, outcome, null, string.Empty, string.Empty, clock.Elapsed)
            {
                Message = outcome == CommandOutcome.TimedOut ? $"Stopped after the {timeout.TotalSeconds:0} s time limit." : "Cancelled.",
            };
        }

        return new CommandResult(request.OperationId, CommandOutcome.Completed, process.ExitCode, await stdout, await stderr, clock.Elapsed);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(2000);
        }
        catch (InvalidOperationException)
        {
            // already exited
        }
    }

    private string? Resolve(ToolDefinition tool)
    {
        foreach (var directory in tool.SearchPaths)
        {
            var dir = Path.IsPathRooted(directory) || toolsRoot is null ? directory : Path.Combine(toolsRoot, directory);
            var candidate = Path.Combine(dir, tool.Executable);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static async Task<bool> HashMatchesAsync(string path, string expected, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return string.Equals(Convert.ToHexStringLower(hash), expected, StringComparison.Ordinal);
    }

    private CommandResult Refuse(CommandRequest request, ToolDefinition? tool, CommandOutcome outcome, string message)
    {
        var result = CommandResult.NotRun(request.OperationId, outcome, Redactor.Scrub(message));
        Record(request, tool, message, result);
        return result;
    }

    private void Record(CommandRequest request, ToolDefinition? tool, string decision, CommandResult result)
    {
        var effective = tool is null ? request.SafetyClass : (SafetyClass)Math.Max((int)tool.SafetyClass, (int)request.SafetyClass);
        audit.Record(new AuditEvent(_time.GetUtcNow(), "command", request.OperationId)
        {
            JobId = permissions.Scope.Job?.Number.Value,
            ToolId = request.ToolId,
            Arguments = Redactor.Scrub(string.Join(' ', request.Arguments)),
            Target = request.Target,
            SafetyClass = effective.ToString(),
            Decision = Redactor.Scrub(decision),
            Outcome = result.Outcome.ToString(),
            ExitCode = result.ExitCode,
            DurationMs = (long)result.Duration.TotalMilliseconds,
            Detail = result.Message is null ? null : Redactor.Scrub(result.Message),
        });
    }
}
