using System.Diagnostics;
using ShivaRescue.Domain;

namespace ShivaRescue.Core;

/// <summary>
/// A read-only diagnostic check. Implementations must never write to customer storage;
/// they are all safety class R by contract.
/// </summary>
public interface IDiagnosticCheck
{
    /// <summary>Stable identifier, for example <c>storage.health</c>.</summary>
    string Id { get; }

    /// <summary>Short name shown while the check runs.</summary>
    string Title { get; }

    /// <summary>Upper bound for the whole check. The orchestrator cancels it after this time.</summary>
    TimeSpan Timeout { get; }

    Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken);
}

public sealed record CheckProgress(int Index, int Total, string CheckId, string Title, CheckState State, TimeSpan Elapsed);

public enum CheckState
{
    Started,
    Completed,
    Failed,
    TimedOut,
}

/// <summary>
/// Runs checks one after another. Sequential on purpose: on a failing disk, parallel reads add load.
/// A failing or hanging check becomes an Error finding; it never stops the rest of the scan.
/// </summary>
public sealed class DiagnosticOrchestrator(IEnumerable<IDiagnosticCheck> checks, TimeProvider? time = null)
{
    private readonly IReadOnlyList<IDiagnosticCheck> _checks = [.. checks];
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public IReadOnlyList<IDiagnosticCheck> Checks => _checks;

    public async Task<IReadOnlyList<Finding>> RunAsync(IProgress<CheckProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var findings = new List<Finding>();

        for (var i = 0; i < _checks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var check = _checks[i];
            var started = Stopwatch.GetTimestamp();
            progress?.Report(new CheckProgress(i + 1, _checks.Count, check.Id, check.Title, CheckState.Started, TimeSpan.Zero));

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(check.Timeout);
            CheckState state;

            try
            {
                findings.AddRange(await check.RunAsync(timeout.Token));
                state = CheckState.Completed;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                findings.Add(Failure(check, $"Check stopped after the {check.Timeout.TotalSeconds:0} s time limit."));
                state = CheckState.TimedOut;
            }
#pragma warning disable CA1031 // One broken check must not abort the scan; the error becomes a finding.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                findings.Add(Failure(check, "Check failed: " + Redactor.Scrub(ex.Message)));
                state = CheckState.Failed;
            }

            progress?.Report(new CheckProgress(i + 1, _checks.Count, check.Id, check.Title, state, Stopwatch.GetElapsedTime(started)));
        }

        return findings;
    }

    private Finding Failure(IDiagnosticCheck check, string summary) =>
        new(check.Id, FindingStatus.Error, summary) { CollectedAt = _time.GetUtcNow() };
}
