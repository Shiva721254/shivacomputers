using System.Diagnostics;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Workflows;

public enum WorkflowOutcome
{
    /// <summary>All steps ran (some may have failed with onFailure = continue).</summary>
    Completed,

    /// <summary>A step failed and its failure behaviour was stop.</summary>
    Stopped,

    /// <summary>A step failed and the technician is sent to another workflow.</summary>
    Routed,

    /// <summary>Waiting for consent or approval; nothing after this point ran.</summary>
    Blocked,

    /// <summary>The workflow did not pass validation; nothing ran.</summary>
    Invalid,

    Cancelled,
}

public sealed record StepRecord(string StepId, string Action, OperationResult Result, TimeSpan Duration);

public sealed record WorkflowRun(
    string WorkflowId,
    string Version,
    WorkflowOutcome Outcome,
    IReadOnlyList<StepRecord> Steps,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<Remediation> Remediation)
{
    public string? RoutedTo { get; init; }

    public string? Detail { get; init; }

    public DateTimeOffset StartedAt { get; init; }

    public DateTimeOffset CompletedAt { get; init; }
}

public sealed record StepProgress(int Index, int Total, string StepId, string Action, OperationResult? Result, TimeSpan Elapsed);

/// <summary>
/// Runs a validated workflow step by step: checks consent and prerequisites, enforces each step's
/// time limit, applies the failure behaviour and records every step in the audit log.
/// A step "fails" when it does not succeed or reports a critical finding; a critical disk therefore
/// stops ordinary repair and routes the technician to a safe path.
/// </summary>
public sealed class WorkflowEngine(ActionRegistry registry, IAuditLog? audit = null)
{
    private readonly IAuditLog _audit = audit ?? NullAuditLog.Instance;

    public ActionRegistry Registry => registry;

    public async Task<WorkflowRun> RunAsync(WorkflowContext context, IProgress<StepProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var workflow = context.Workflow;
        var job = context.Job;
        var started = context.Time.GetUtcNow();
        var steps = new List<StepRecord>();

        WorkflowRun Finish(WorkflowOutcome outcome, string? detail = null, string? routedTo = null)
        {
            var remediation = new List<Remediation>(steps.SelectMany(s => s.Result.Remediation));
            remediation.AddRange(Reporting.RemediationAdvisor.From(context.Findings));
            if (routedTo is not null)
            {
                remediation.Insert(0, new Remediation("route", SafetyClass.Read, $"Stop ordinary repair. Continue with workflow '{routedTo}'."));
            }

            var run = new WorkflowRun(workflow.WorkflowId, workflow.Version, outcome, steps, [.. context.Findings], Dedupe(remediation))
            {
                RoutedTo = routedTo,
                Detail = detail,
                StartedAt = started,
                CompletedAt = context.Time.GetUtcNow(),
            };
            Audit(context, "workflow", workflow.WorkflowId, outcome.ToString(), detail ?? routedTo);
            return run;
        }

        var validation = WorkflowValidator.Validate(workflow, registry);
        if (!validation.IsValid)
        {
            return Finish(WorkflowOutcome.Invalid, string.Join(" ", validation.Errors));
        }

        var now = context.Time.GetUtcNow();
        var missingConsent = workflow.RequiresConsent.Where(s => !job.HasValidConsent(s, now)).ToList();
        if (missingConsent.Count > 0)
        {
            return Finish(WorkflowOutcome.Blocked, "Customer consent missing: " + string.Join(", ", missingConsent));
        }

        var succeeded = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < workflow.Steps.Count; i++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Finish(WorkflowOutcome.Cancelled, "Cancelled by the technician.");
            }

            var step = workflow.Steps[i];
            var action = registry.Find(step.Action)!;
            context.CurrentStepIndex = i;
            progress?.Report(new StepProgress(i + 1, workflow.Steps.Count, step.Id, step.Action, null, TimeSpan.Zero));

            var clock = Stopwatch.StartNew();
            OperationResult result;

            var unmet = step.Requires.Where(r => !succeeded.Contains(r)).ToList();
            if (unmet.Count > 0)
            {
                result = OperationResult.Of(step.Id, OperationOutcome.Blocked, "Prerequisite did not succeed: " + string.Join(", ", unmet));
            }
            else
            {
                result = await ExecuteStepAsync(action, step, context, cancellationToken);
            }

            clock.Stop();
            steps.Add(new StepRecord(step.Id, step.Action, result, clock.Elapsed));
            context.AddFindings(result.Findings);
            if (job.Stage == JobStage.Diagnose && result.Findings.Count > 0)
            {
                job.AddFindings(result.Findings);
            }

            Audit(context, "workflow-step", step.Id, result.Outcome.ToString(), result.Detail, clock.Elapsed);
            progress?.Report(new StepProgress(i + 1, workflow.Steps.Count, step.Id, step.Action, result, clock.Elapsed));

            if (result.Outcome == OperationOutcome.Cancelled)
            {
                return Finish(WorkflowOutcome.Cancelled, "Cancelled by the technician.");
            }

            var failed = !result.Succeeded || result.Findings.Any(f => f.Status == FindingStatus.Critical);
            if (!failed)
            {
                succeeded.Add(step.Id);
                continue;
            }

            if (result.Outcome == OperationOutcome.Blocked)
            {
                return Finish(WorkflowOutcome.Blocked, $"{step.Id}: {result.Detail}");
            }

            switch (step.OnFailure.Mode)
            {
                case FailureMode.Continue:
                    if (result.Succeeded)
                    {
                        succeeded.Add(step.Id); // ran correctly; it found a problem, which is its job
                    }

                    continue;
                case FailureMode.Route:
                    return Finish(WorkflowOutcome.Routed, $"{step.Id} reported a problem.", step.OnFailure.RouteTo);
                default:
                    return Finish(WorkflowOutcome.Stopped, $"{step.Id}: {result.Detail ?? "reported a critical finding."}");
            }
        }

        return Finish(WorkflowOutcome.Completed);
    }

    private static async Task<OperationResult> ExecuteStepAsync(IWorkflowAction action, WorkflowStep step, WorkflowContext context, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var timeout = step.Timeout ?? action.DefaultTimeout;
        limit.CancelAfter(timeout);
        try
        {
            var result = await action.ExecuteAsync(context, limit.Token);
            return result with { OperationId = step.Id };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResult.Of(step.Id, OperationOutcome.Cancelled, "Cancelled by the technician.");
        }
        catch (OperationCanceledException)
        {
            return OperationResult.Of(step.Id, OperationOutcome.TimedOut, $"Stopped after the {timeout.TotalSeconds:0} s time limit.");
        }
#pragma warning disable CA1031 // A failing action becomes a step result; it must not crash the run.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            return OperationResult.Of(step.Id, OperationOutcome.Failed, Redactor.Scrub(ex.Message));
        }
    }

    private void Audit(WorkflowContext context, string kind, string operationId, string outcome, string? detail, TimeSpan? duration = null) =>
        _audit.Record(new AuditEvent(context.Time.GetUtcNow(), kind, operationId)
        {
            JobId = context.Job.Number.Value,
            Outcome = outcome,
            Detail = detail is null ? null : Redactor.Scrub(detail),
            DurationMs = duration is null ? null : (long)duration.Value.TotalMilliseconds,
        });

    private static List<Remediation> Dedupe(List<Remediation> items) =>
        [.. items.GroupBy(r => (r.Id, r.Target)).Select(g => g.First())];
}
