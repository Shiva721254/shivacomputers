using ShivaRescue.Domain;

namespace ShivaRescue.Tests;

public class JobNumberTests
{
    [Theory]
    [InlineData("SC-2026-0142")]
    [InlineData("SC-2027-0001")]
    public void Valid_numbers_parse(string value) => Assert.Equal(value, JobNumber.Parse(value).Value);

    [Theory]
    [InlineData("SC-26-0142")]
    [InlineData("sc-2026-0142")]
    [InlineData("SC-2026-142")]
    [InlineData("SC-2026-0142; rm -rf /")]
    [InlineData("")]
    public void Invalid_numbers_are_rejected(string value) => Assert.False(JobNumber.TryParse(value, out _));

    [Fact]
    public void Create_pads_the_sequence() => Assert.Equal("SC-2026-0007", JobNumber.Create(2026, 7).Value);
}

public class ApprovalPolicyTests
{
    private static readonly DateTimeOffset Now = Fixtures.Now;

    private static RepairJob JobWithConsent(params ConsentScope[] scopes)
    {
        var job = new RepairJob(JobNumber.Create(2026, 1), "CUST-001", Now.AddHours(-1));
        foreach (var scope in scopes)
        {
            job.RecordConsent(new ConsentRecord(scope, "customer", "signed intake form", Now.AddMinutes(-30)));
        }

        return job;
    }

    private static RepairJob InPlanStage(RepairJob job)
    {
        job.Advance(Now); // Diagnose
        job.Advance(Now); // Plan
        return job;
    }

    private static PlannedAction Action(SafetyClass safety, string id = "a1") =>
        new(id, "test", safety, "nvme0n1", "test action") { TargetSerialHash = "hmac:aaaa" };

    [Fact]
    public void Nothing_is_allowed_without_job_consent()
    {
        var job = JobWithConsent();
        var decision = ApprovalPolicy.Evaluate(job, Action(SafetyClass.Read), Now);
        Assert.False(decision.Allowed);
    }

    [Fact]
    public void Read_only_actions_are_covered_by_job_consent() =>
        Assert.True(ApprovalPolicy.Evaluate(JobWithConsent(ConsentScope.Diagnose), Action(SafetyClass.Read), Now).Allowed);

    [Fact]
    public void Revoked_consent_blocks_everything()
    {
        var job = JobWithConsent(ConsentScope.Diagnose);
        job.RevokeConsent(ConsentScope.Diagnose, Now.AddMinutes(-1));
        Assert.False(ApprovalPolicy.Evaluate(job, Action(SafetyClass.Read), Now).Allowed);
    }

    [Fact]
    public void Expired_consent_blocks_everything()
    {
        var job = new RepairJob(JobNumber.Create(2026, 2), "CUST-002", Now.AddDays(-3));
        job.RecordConsent(new ConsentRecord(ConsentScope.Diagnose, "customer", "form", Now.AddDays(-3), Now.AddDays(-1)));
        Assert.False(ApprovalPolicy.Evaluate(job, Action(SafetyClass.Read), Now).Allowed);
    }

    [Fact]
    public void Copy_out_needs_copy_consent_and_an_encrypted_destination()
    {
        var withoutCopyConsent = JobWithConsent(ConsentScope.Diagnose);
        Assert.False(ApprovalPolicy.Evaluate(withoutCopyConsent, Action(SafetyClass.CopyOut) with { DestinationEncrypted = true }, Now).Allowed);

        var job = JobWithConsent(ConsentScope.Diagnose, ConsentScope.CopyData);
        Assert.False(ApprovalPolicy.Evaluate(job, Action(SafetyClass.CopyOut), Now).Allowed);
        Assert.True(ApprovalPolicy.Evaluate(job, Action(SafetyClass.CopyOut) with { DestinationEncrypted = true }, Now).Allowed);
    }

    [Fact]
    public void Write_actions_need_approval_for_that_specific_action()
    {
        var job = InPlanStage(JobWithConsent(ConsentScope.Diagnose));
        job.PlanAction(Action(SafetyClass.Write, "fix-bcd"));
        job.PlanAction(Action(SafetyClass.Write, "other"));
        Assert.False(ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Allowed);

        job.RecordApproval(new Approval("other", "customer", "signature", Now.AddMinutes(-1)));
        Assert.False(ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Allowed);

        job.RecordApproval(new Approval("fix-bcd", "customer", "signature", Now.AddMinutes(-1)));
        Assert.True(ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Allowed);
    }

    [Fact]
    public void Approval_given_in_the_future_does_not_count()
    {
        var job = InPlanStage(JobWithConsent(ConsentScope.Diagnose));
        job.PlanAction(Action(SafetyClass.Write));
        job.RecordApproval(new Approval("a1", "customer", "signature", Now.AddMinutes(5)));
        Assert.False(ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Allowed);
    }

    [Fact]
    public void Destructive_actions_need_backup_second_confirmation_and_matching_disk()
    {
        var job = InPlanStage(JobWithConsent(ConsentScope.Diagnose));
        job.PlanAction(Action(SafetyClass.Destructive));
        var basic = new Approval("a1", "customer", "signature", Now.AddMinutes(-2));

        job.RecordApproval(basic);
        Assert.Contains("backup", ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Reason, StringComparison.Ordinal);

        job.RecordApproval(basic with { ApprovedAt = Now.AddMinutes(-1), BackupVerifiedOrWaived = true });
        Assert.Contains("second", ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Reason, StringComparison.Ordinal);

        job.RecordApproval(basic with { ApprovedAt = Now.AddSeconds(-30), BackupVerifiedOrWaived = true, SecondConfirmation = true, ConfirmedSerialHash = "hmac:bbbb" });
        Assert.Contains("does not match", ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Reason, StringComparison.Ordinal);

        job.RecordApproval(basic with { ApprovedAt = Now.AddSeconds(-10), BackupVerifiedOrWaived = true, SecondConfirmation = true, ConfirmedSerialHash = "hmac:aaaa" });
        Assert.True(ApprovalPolicy.Evaluate(job, job.Actions[0], Now).Allowed);
    }
}

public class RepairJobTests
{
    private static readonly DateTimeOffset Now = Fixtures.Now;

    [Fact]
    public void Diagnosis_cannot_start_without_consent()
    {
        var job = new RepairJob(JobNumber.Create(2026, 3), "CUST-003", Now);
        Assert.Throws<InvalidOperationException>(() => job.Advance(Now));
        Assert.Equal(JobStage.Intake, job.Stage);
    }

    [Fact]
    public void Repair_stage_needs_an_approved_action()
    {
        var job = new RepairJob(JobNumber.Create(2026, 4), "CUST-004", Now);
        job.RecordConsent(new ConsentRecord(ConsentScope.Diagnose, "customer", "form", Now));
        job.Advance(Now);
        job.Advance(Now);
        job.PlanAction(new PlannedAction("a1", "boot-repair", SafetyClass.Write, "nvme0n1", "Repair BCD"));
        job.Advance(Now);

        Assert.Equal(JobStage.Approve, job.Stage);
        Assert.Throws<InvalidOperationException>(() => job.Advance(Now));

        job.RecordApproval(new Approval("a1", "customer", "signature", Now));
        job.Advance(Now);
        Assert.Equal(JobStage.Repair, job.Stage);
    }

    [Fact]
    public void Findings_are_only_accepted_during_diagnosis()
    {
        var job = new RepairJob(JobNumber.Create(2026, 5), "CUST-005", Now);
        var finding = new Finding("hardware.cpu", FindingStatus.Pass, "ok");
        Assert.Throws<InvalidOperationException>(() => job.AddFindings([finding]));

        job.RecordConsent(new ConsentRecord(ConsentScope.Diagnose, "customer", "form", Now));
        job.Advance(Now);
        job.AddFindings([finding]);
        Assert.Single(job.Findings);
    }

    [Fact]
    public void Unknown_actions_cannot_be_approved()
    {
        var job = new RepairJob(JobNumber.Create(2026, 6), "CUST-006", Now);
        Assert.Throws<InvalidOperationException>(() => job.RecordApproval(new Approval("ghost", "customer", "signature", Now)));
    }
}
