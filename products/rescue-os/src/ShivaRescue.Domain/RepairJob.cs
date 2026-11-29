namespace ShivaRescue.Domain;

/// <summary>
/// The central record of one repair. It enforces the workflow order:
/// no diagnosis without consent, no repair without at least one approval.
/// </summary>
public sealed class RepairJob
{
    private readonly List<ConsentRecord> _consents = [];
    private readonly List<Finding> _findings = [];
    private readonly List<PlannedAction> _actions = [];
    private readonly List<Approval> _approvals = [];

    public RepairJob(JobNumber number, string customerReference, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerReference);
        Number = number;
        CustomerReference = customerReference;
        CreatedAt = createdAt;
    }

    public JobNumber Number { get; }

    /// <summary>Reference to the customer record. Not a name or address: keeps the job file minimal.</summary>
    public string CustomerReference { get; }

    public DateTimeOffset CreatedAt { get; }

    public JobStage Stage { get; private set; } = JobStage.Intake;

    public IReadOnlyList<ConsentRecord> Consents => _consents;

    public IReadOnlyList<Finding> Findings => _findings;

    public IReadOnlyList<PlannedAction> Actions => _actions;

    public IReadOnlyList<Approval> Approvals => _approvals;

    public void RecordConsent(ConsentRecord consent)
    {
        ArgumentNullException.ThrowIfNull(consent);
        _consents.Add(consent);
    }

    public void RevokeConsent(ConsentScope scope, DateTimeOffset at)
    {
        for (var i = 0; i < _consents.Count; i++)
        {
            if (_consents[i].Scope == scope && _consents[i].RevokedAt is null)
            {
                _consents[i] = _consents[i] with { RevokedAt = at };
            }
        }
    }

    public bool HasValidConsent(ConsentScope scope, DateTimeOffset at) =>
        _consents.Exists(c => c.Scope == scope && c.IsValidAt(at));

    public void AddFindings(IEnumerable<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        if (Stage != JobStage.Diagnose)
        {
            throw new InvalidOperationException($"Findings can only be added in the Diagnose stage (current: {Stage}).");
        }

        _findings.AddRange(findings);
    }

    public void PlanAction(PlannedAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (Stage is not (JobStage.Plan or JobStage.Approve))
        {
            throw new InvalidOperationException($"Actions are planned in the Plan stage (current: {Stage}).");
        }

        if (_actions.Exists(a => a.Id == action.Id))
        {
            throw new InvalidOperationException($"Action '{action.Id}' is already planned.");
        }

        _actions.Add(action);
    }

    public void RecordApproval(Approval approval)
    {
        ArgumentNullException.ThrowIfNull(approval);
        if (!_actions.Exists(a => a.Id == approval.ActionId))
        {
            throw new InvalidOperationException($"Cannot approve unknown action '{approval.ActionId}'.");
        }

        _approvals.Add(approval);
    }

    public Approval? FindApproval(string actionId, DateTimeOffset at) =>
        _approvals.FindLast(a => a.ActionId == actionId && a.ApprovedAt <= at);

    /// <summary>Moves the job to the next stage, after checking that stage's entry condition.</summary>
    public void Advance(DateTimeOffset at)
    {
        var next = Stage switch
        {
            JobStage.Intake when !HasValidConsent(ConsentScope.Diagnose, at) =>
                throw new InvalidOperationException("Record the customer's consent before starting the diagnosis."),
            JobStage.Approve when _approvals.Count == 0 =>
                throw new InvalidOperationException("No action has been approved; the job cannot enter the Repair stage."),
            JobStage.Deliver => throw new InvalidOperationException("The job is already in its final stage."),
            _ => Stage + 1,
        };

        Stage = next;
    }
}
